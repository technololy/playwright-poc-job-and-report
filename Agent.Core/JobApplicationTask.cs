using Microsoft.Playwright;
using System.Text.Json;

namespace Agent.Core;

public class JobApplicationTask : IAutomationTask
{
    public string TaskName => "Apply for Jobs";

    public async Task ExecuteAsync(IPage page, ILlmProvider llmProvider, AutomationPayload payload, Func<string, Task<string>> onUserInterventionNeeded)
    {
        string targetUrl = payload.TargetUrls.FirstOrDefault() ?? "https://example.com/jobs";
        await page.GotoAsync(targetUrl);

        bool isComplete = false;
        int maxSteps = 15;
        int stepCount = 0;

        while (!isComplete && stepCount < maxSteps)
        {
            stepCount++;
            
            // 1. Take a screenshot (Viewport only is usually better for local vision models)
            var screenshotBytes = await page.ScreenshotAsync(new PageScreenshotOptions 
            { 
                FullPage = false 
            });
            string base64Image = Convert.ToBase64String(screenshotBytes);

            // 2. Build the System Prompt
            string systemPrompt = @"You are an AI job application assistant navigating a web page.
Analyze the screenshot and decide the next action to progress the job application.
Respond STRICTLY in JSON format with the following schema:
{
  ""status"": ""continue"" | ""complete"" | ""stuck"",
  ""action"": ""click"" | ""fill"" | ""none"",
  ""x"": 0,
  ""y"": 0,
  ""textToFill"": """",
  ""reasoning"": ""Your thought process here""
}
If you need to interact with an element, provide the exact x and y coordinates of the center of the element.
If the form is submitted and the process is done, return status: 'complete'.
If you are stuck (e.g. captcha, unknown field), return status: 'stuck'.";

            // 3. Ask the LLM
            string aiResponseRaw = await llmProvider.AnalyzeScreenAsync(systemPrompt, base64Image);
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

                if (action == "click")
                {
                    int x = root.GetProperty("x").GetInt32();
                    int y = root.GetProperty("y").GetInt32();
                    Console.WriteLine($"[Action]: Clicking at ({x}, {y})");
                    await page.Mouse.ClickAsync(x, y);
                    await Task.Delay(2000); // wait for page to react
                }
                else if (action == "fill")
                {
                    int x = root.GetProperty("x").GetInt32();
                    int y = root.GetProperty("y").GetInt32();
                    string text = root.GetProperty("textToFill").GetString() ?? "";
                    
                    Console.WriteLine($"[Action]: Filling text '{text}' at ({x}, {y})");
                    // Click to focus, then type
                    await page.Mouse.ClickAsync(x, y);
                    await page.Keyboard.TypeAsync(text);
                    await Task.Delay(1000);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[Error]: Failed to parse or execute AI instruction: {ex.Message}");
                // In a real scenario, we might retry or ask for human help
            }
        }
    }
}
