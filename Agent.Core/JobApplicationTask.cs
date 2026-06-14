using Microsoft.Playwright;
using System.Text.Json;
using UglyToad.PdfPig;
using System.Text;
using Agent.Core.Perception;

namespace Agent.Core;

public class JobApplicationTask : IAutomationTask
{
    public string TaskName => "Apply for Jobs";

    private readonly IPerceptionStrategy _perceptionStrategy = new SetOfMarkStrategy();

    public async Task ExecuteAsync(IPage page, ILlmProvider llmProvider, AutomationPayload payload, Func<string, Task<string>> onUserInterventionNeeded)
    {
        string targetUrl = payload.TargetUrls.FirstOrDefault() ?? "https://example.com/jobs";
        await page.GotoAsync(targetUrl);

        string cvText = "";
        if (!string.IsNullOrEmpty(payload.CvFilePath) && System.IO.File.Exists(payload.CvFilePath))
        {
            try
            {
                using (PdfDocument document = PdfDocument.Open(payload.CvFilePath))
                {
                    var sb = new StringBuilder();
                    foreach (var pdfPage in document.GetPages())
                    {
                        sb.AppendLine(pdfPage.Text);
                    }
                    cvText = sb.ToString();
                }
                Console.WriteLine($"[JobApplicationTask] Extracted {cvText.Length} characters from CV.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[Error]: Failed to extract text from CV: {ex.Message}");
            }
        }

        bool isComplete = false;
        int maxSteps = 15;
        int stepCount = 0;
        string pendingUserInstruction = "";
        string lastActionRecord = "";
        int duplicateActionCount = 0;

        while (!isComplete && stepCount < maxSteps)
        {
            stepCount++;
            
            if (page.Context.Pages.Count > 0)
            {
                page = page.Context.Pages[^1];
                await page.BringToFrontAsync();
            }
            
            // 1. Perceive the page (Screenshot + optional JS injection like Set-of-Mark)
            PerceptionResult perception;
            try 
            {
                perception = await _perceptionStrategy.PerceiveAsync(page);
            }
            catch (Microsoft.Playwright.PlaywrightException ex) when (ex.Message.Contains("Execution context was destroyed"))
            {
                Console.WriteLine("[JobApplicationTask] Navigation detected during perception. Waiting for page to load and retrying...");
                await Task.Delay(2000);
                continue;
            }

            // 2. Build the System Prompt
            string autoConsentInstruction = payload.AutoConsentCookies 
                ? "If you see a cookie consent, privacy policy, or GDPR banner, you must click the 'Agree', 'Accept', 'Accept All' or similarly worded button by returning action: 'click' and its corresponding elementId.\n" 
                : "";

            string customUserInstructions = !string.IsNullOrWhiteSpace(payload.CustomInstructions)
                ? $"\n--- USER CUSTOM INSTRUCTIONS (OBEY THESE STRICTLY) ---\n{payload.CustomInstructions}\n-----------------------------------------------------\n"
                : "";

            string manualInstructionInjection = !string.IsNullOrWhiteSpace(pendingUserInstruction)
                ? $"\n[URGENT MANUAL OVERRIDE FROM USER]: {pendingUserInstruction}\nYou MUST obey this instruction in your next action.\n"
                : "";

            string safeCvText = cvText.Length > 3000 ? cvText.Substring(0, 3000) + "\n...[TRUNCATED FOR LENGTH]" : cvText;

            string systemPrompt = $@"You are an autonomous AI web agent applying for a job on behalf of the user.
Your goal is to navigate the page, fill out the job application using the provided CV, and submit it.
You must return your response STRICTLY as a JSON object matching the requested schema.

THE GOLDEN RULES OF YOUR TASK:
1. On every page, your primary objective is to look for links to specific job details or job postings. Click the job details link, and then look for the button to 'Apply' or something similar to that particular job.
2. Different websites present this differently, but you must always drill down into a specific job posting before applying.
3. If you encounter a login wall, you must try to bypass it (e.g. 'Apply as Guest', or navigate back). If there is absolutely no bypass and login is mandatory, you must return status 'stuck' and trigger the user to enter the login details themselves, then tell you when to continue with the RequestUserIntervention.
4. Never actively search for a login page or click 'Sign In' unless it is a mandatory wall.
{autoConsentInstruction}{customUserInstructions}{manualInstructionInjection}
Perception Strategy Information:
{perception.SystemPromptAdditions}

Here is the applicant's CV/Resume text to use for filling out forms:
--- CV START ---
{safeCvText}
--- CV END ---";

            // Clear it so it only applies once
            pendingUserInstruction = "";

            // 3. Ask the LLM
            string aiResponseRaw = await llmProvider.AnalyzeScreenAsync(systemPrompt, perception.Base64Screenshot);
            Console.WriteLine($"\n[Step {stepCount}] AI Response Raw: {aiResponseRaw}");

            // Clean up Markdown backticks if the LLM wrapped the JSON (common with local models)
            string jsonContent = aiResponseRaw.Replace("```json", "").Replace("```", "").Trim();

            // 4. Parse the Action
            try 
            {
                using var doc = JsonDocument.Parse(jsonContent);
                var root = doc.RootElement;
                
                string status = root.GetProperty("status").GetString() ?? "stuck";
                string reasoning = root.GetProperty("reasoning").GetString() ?? "";
                
                Console.WriteLine($"[Reasoning]: {reasoning}");

                if (status == "complete")
                {
                    Console.WriteLine("Task complete!");
                    isComplete = true;
                    break;
                }
                
                if (status == "stuck")
                {
                    string userResponse = await onUserInterventionNeeded($"I am stuck. Reasoning: {reasoning}. What should I do? (If manual login needed, log in on the browser and click continue).");
                    Console.WriteLine($"[JobApplicationTask] User replied with: {userResponse}");
                    pendingUserInstruction = userResponse;
                    // Wait a moment in case the user manually fixed the page, then continue the loop.
                    await Task.Delay(2000);
                    continue;
                }

                string action = root.GetProperty("action").GetString() ?? "none";
                string textToFill = root.TryGetProperty("textToFill", out var textProp) ? textProp.GetString() : "";

                string currentActionRecord = $"{action}_{textToFill}";
                if (root.TryGetProperty("elementId", out var idProp) && idProp.TryGetInt32(out int elId))
                {
                    currentActionRecord += $"_{elId}";
                }
                
                if (currentActionRecord == lastActionRecord && action != "none")
                {
                    duplicateActionCount++;
                }
                else
                {
                    lastActionRecord = currentActionRecord;
                    duplicateActionCount = 0;
                }

                if (duplicateActionCount >= 3)
                {
                    Console.WriteLine("[Warning] AI is caught in a loop. Forcing STUCK status.");
                    string userResponse = await onUserInterventionNeeded("I am caught in a loop. I tried the exact same action 3 times and nothing changed. What should I do?");
                    Console.WriteLine($"[JobApplicationTask] User replied with: {userResponse}");
                    pendingUserInstruction = userResponse;
                    duplicateActionCount = 0;
                    await Task.Delay(2000);
                    continue;
                }

                if (action == "click" || action == "fill")
                {
                    int x = 0;
                    int y = 0;

                    if (root.TryGetProperty("elementId", out var elementIdProp) && elementIdProp.TryGetInt32(out int elementId))
                    {
                        if (perception.CoordinateMap.TryGetValue(elementId, out var coords))
                        {
                            x = coords.X;
                            y = coords.Y;
                        }
                        else
                        {
                            Console.WriteLine($"[Error]: AI returned elementId {elementId} but it was not found in the coordinate map. Retrying...");
                            if (perception.CleanupAction != null) await perception.CleanupAction();
                            continue;
                        }
                    }
                    else
                    {
                        // Fallback to x,y if strategy is raw screenshot
                        x = root.GetProperty("x").GetInt32();
                        y = root.GetProperty("y").GetInt32();
                    }

                    // Clean up overlays before performing actions so they don't block clicks!
                    if (perception.CleanupAction != null)
                    {
                        await perception.CleanupAction();
                        await Task.Delay(200); // Give DOM a moment to settle
                    }

                    if (!string.IsNullOrWhiteSpace(textToFill))
                    {
                        Console.WriteLine($"[Action]: Clicking and filling text '{textToFill}' at ({x}, {y})");
                        // Click to focus, then type
                        await page.Mouse.ClickAsync(x, y);
                        await page.Keyboard.TypeAsync(textToFill);
                        await Task.Delay(1000);
                    }
                    else
                    {
                        Console.WriteLine($"[Action]: Clicking at ({x}, {y})");
                        await page.Mouse.ClickAsync(x, y);
                        await Task.Delay(2000); // wait for page to react
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[Error]: Failed to parse or execute AI instruction: {ex.Message}");
                // Ensure cleanup happens even on error
                if (perception.CleanupAction != null) await perception.CleanupAction();
            }
        }
    }
}
