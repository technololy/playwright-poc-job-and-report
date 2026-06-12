using Microsoft.AspNetCore.SignalR;
using Agent.Core;

namespace Agent.Host;

public class AgentHub : Hub
{
    private readonly PlaywrightEngine _playwrightEngine;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<AgentHub> _logger;

    public AgentHub(PlaywrightEngine playwrightEngine, IServiceProvider serviceProvider, ILogger<AgentHub> logger)
    {
        _playwrightEngine = playwrightEngine;
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    public async Task StartTask(string taskName, AutomationPayload payload)
    {
        _logger.LogInformation("Starting task {TaskName}", taskName);
        
        try
        {
            IAutomationTask taskToRun = taskName switch
            {
                "Apply for Jobs" => _serviceProvider.GetRequiredService<JobApplicationTask>(),
                "Extract Banking Reports" => _serviceProvider.GetRequiredService<BankingReportTask>(),
                _ => throw new InvalidOperationException($"Unknown task '{taskName}' selected.")
            };

            await _playwrightEngine.RunTaskAsync(taskToRun, payload, async (question) =>
            {
                _logger.LogInformation("Requesting user intervention: {Question}", question);
                // Call back to the specific client that started the task
                var answer = await Clients.Caller.InvokeAsync<string>("RequestUserIntervention", question, CancellationToken.None);
                _logger.LogInformation("User answered: {Answer}", answer);
                return answer;
            });

            await Clients.Caller.SendAsync("TaskCompleted", taskName);
            _logger.LogInformation("Task {TaskName} completed successfully.", taskName);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Task {TaskName} failed with error: {Message}", taskName, ex.Message);
            await Clients.Caller.SendAsync("TaskFailed", taskName, ex.Message);
        }
    }
}
