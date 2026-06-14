using Microsoft.Playwright;
using System;
using System.Threading.Tasks;

namespace Agent.Core.Perception;

public class RawScreenshotStrategy : IPerceptionStrategy
{
    public async Task<PerceptionResult> PerceiveAsync(IPage page)
    {
        var screenshotBytes = await page.ScreenshotAsync(new PageScreenshotOptions 
        { 
            FullPage = false 
        });
        
        string base64Image = Convert.ToBase64String(screenshotBytes);

        string promptAdditions = @"Respond STRICTLY in JSON format with the following schema:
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

        return new PerceptionResult
        {
            Base64Screenshot = base64Image,
            SystemPromptAdditions = promptAdditions
        };
    }
}
