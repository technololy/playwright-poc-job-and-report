using Microsoft.Playwright;

namespace Agent.Core;

public interface IAutomationTask
{
    string TaskName { get; }
    Task ExecuteAsync(IPage page, ILlmProvider llmProvider, AutomationPayload payload, Func<string, Task<string>> onUserInterventionNeeded);
}
