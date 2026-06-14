namespace Agent.Core;

public class AutomationPayload
{
    public List<string> TargetUrls { get; set; } = new();
    public string CvFilePath { get; set; } = string.Empty;
    public bool AutoConsentCookies { get; set; } = true;
    public string CustomInstructions { get; set; } = string.Empty;
}
