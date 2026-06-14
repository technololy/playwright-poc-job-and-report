using Microsoft.Playwright;

namespace Agent.Core;

public class PlaywrightEngine
{
    private readonly ILlmProvider _llmProvider;

    public PlaywrightEngine(ILlmProvider llmProvider)
    {
        _llmProvider = llmProvider;
    }

    public async Task RunTaskAsync(IAutomationTask task, AutomationPayload payload, Func<string, Task<string>> onUserInterventionNeeded)
    {
        using var playwright = await Playwright.CreateAsync();
        
        await using var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = false, // Changed so you can visibly see the browser executing!
            SlowMo = 500 // Slows down Playwright operations by 500ms so you can actually watch it work
        });

        var context = await browser.NewContextAsync();
        var page = await context.NewPageAsync();

        await task.ExecuteAsync(page, _llmProvider, payload, onUserInterventionNeeded);
    }
}
