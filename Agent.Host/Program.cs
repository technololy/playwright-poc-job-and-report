using Agent.Core;
using Agent.Host;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddSignalR();

// Logging
builder.Logging.AddConsole();
builder.Logging.AddDebug();

// Register Engine & AI
builder.Services.AddSingleton<ILlmProvider>(sp => 
    new OpenAiCompatibleLlmProvider(
        baseUrl: "http://localhost:1234/v1/", 
        apiKey: "dummy-key", 
        modelName: "local-model"
    ));

builder.Services.AddTransient<PlaywrightEngine>();
builder.Services.AddTransient<JobApplicationTask>();
builder.Services.AddTransient<BankingReportTask>();

var app = builder.Build();

app.MapHub<AgentHub>("/agentHub");

app.Run();
