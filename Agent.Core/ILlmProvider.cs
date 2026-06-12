namespace Agent.Core;

public interface ILlmProvider
{
    Task<string> AnalyzeScreenAsync(string systemPrompt, string base64Screenshot);
}
