namespace Agent.Core.Perception;

using Microsoft.Playwright;
using System.Collections.Generic;
using System.Threading.Tasks;
using System;

public class PerceptionResult
{
    public string Base64Screenshot { get; set; } = string.Empty;
    public string SystemPromptAdditions { get; set; } = string.Empty;
    public Dictionary<int, (int X, int Y)> CoordinateMap { get; set; } = new();
    public Func<Task>? CleanupAction { get; set; }
}

public interface IPerceptionStrategy
{
    Task<PerceptionResult> PerceiveAsync(IPage page);
}
