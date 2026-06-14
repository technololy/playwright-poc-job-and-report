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

        while (!isComplete && stepCount < maxSteps)
        {
            stepCount++;
            
            // 1. Perceive the page (Screenshot + optional JS injection like Set-of-Mark)
            var perception = await _perceptionStrategy.PerceiveAsync(page);

            // 2. Build the System Prompt
            string autoConsentInstruction = payload.AutoConsentCookies 
                ? "If you see a cookie consent, privacy policy, or GDPR banner, you must always choose the action to 'Agree', 'Accept All', or close it to proceed to the main content.\n" 
                : "";

            string systemPrompt = $@"You are an AI job application assistant navigating a web page.
Analyze the screenshot and decide the next action to progress the job application.
{autoConsentInstruction}
Here is the applicant's CV/Resume text to use for filling out forms:
--- CV START ---
{cvText}
--- CV END ---

{perception.SystemPromptAdditions}";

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
                    string userResponse = await onUserInterventionNeeded($"I am stuck. Reasoning: {reasoning}. What should I do?");
                    Console.WriteLine($"[JobApplicationTask] User replied with: {userResponse}");
                    // Wait a moment in case the user manually fixed the page, then continue the loop.
                    await Task.Delay(2000);
                    continue;
                }

                string action = root.GetProperty("action").GetString() ?? "none";
                string textToFill = root.TryGetProperty("textToFill", out var textProp) ? textProp.GetString() : "";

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
