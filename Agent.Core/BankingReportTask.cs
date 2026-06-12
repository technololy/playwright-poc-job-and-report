using Microsoft.Playwright;

namespace Agent.Core;

public class BankingReportTask : IAutomationTask
{
    public string TaskName => "Extract Banking Reports";

    public async Task ExecuteAsync(IPage page, ILlmProvider llmProvider, AutomationPayload payload, Func<string, Task<string>> onUserInterventionNeeded)
    {
        await page.GotoAsync("https://example.com/bank");

        var screenshotBytes = await page.ScreenshotAsync(new PageScreenshotOptions 
        { 
            FullPage = true 
        });
        
        string base64Image = Convert.ToBase64String(screenshotBytes);

        string systemPrompt = "You are a financial data extraction assistant. Find the 'Download CSV' button or read the current balance shown on the screen.";
        string aiResponse = await llmProvider.AnalyzeScreenAsync(systemPrompt, base64Image);

        Console.WriteLine($"[BankingReportTask] AI Response: {aiResponse}");
    }
}
