using Microsoft.Playwright;
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;

namespace Agent.Core.Perception;

public class SetOfMarkStrategy : IPerceptionStrategy
{
    public async Task<PerceptionResult> PerceiveAsync(IPage page)
    {
        // 1. Inject JavaScript to draw bounding boxes and assign IDs
        string script = @"() => {
            const allNodes = Array.from(document.querySelectorAll('*'));
            const elements = allNodes.filter(el => {
                const tagName = el.tagName.toLowerCase();
                const isInteractiveTag = ['a', 'button', 'input', 'select', 'textarea'].includes(tagName);
                const hasInteractiveRole = el.getAttribute('role') === 'button' || el.getAttribute('role') === 'link';
                const isPointer = window.getComputedStyle(el).cursor === 'pointer';
                const hasOnClick = el.hasAttribute('onclick');
                return isInteractiveTag || hasInteractiveRole || isPointer || hasOnClick;
            });
            const map = {};
            let id = 1;
            elements.forEach(el => {
                const rect = el.getBoundingClientRect();
                // Filter out invisible elements
                if (rect.width > 0 && rect.height > 0 && window.getComputedStyle(el).visibility !== 'hidden' && window.getComputedStyle(el).display !== 'none') {
                    const overlay = document.createElement('div');
                    overlay.style.position = 'absolute';
                    overlay.style.left = (rect.left + window.scrollX) + 'px';
                    overlay.style.top = (rect.top + window.scrollY) + 'px';
                    overlay.style.width = rect.width + 'px';
                    overlay.style.height = rect.height + 'px';
                    overlay.style.border = '2px solid red';
                    overlay.style.pointerEvents = 'none';
                    overlay.style.zIndex = '999999';
                    overlay.className = 'som-overlay';
                    
                    const label = document.createElement('div');
                    label.textContent = id;
                    label.style.position = 'absolute';
                    label.style.top = '0';
                    label.style.left = '0';
                    label.style.backgroundColor = 'yellow';
                    label.style.color = 'black';
                    label.style.fontSize = '12px';
                    label.style.fontWeight = 'bold';
                    label.style.padding = '1px 3px';
                    label.style.pointerEvents = 'none';
                    overlay.appendChild(label);
                    
                    document.body.appendChild(overlay);
                    
                    let text = el.innerText || el.value || el.getAttribute('aria-label') || el.getAttribute('placeholder') || '';
                    if (typeof text === 'string') text = text.substring(0, 50).trim();
                    map[id] = { 
                        x: Math.round(rect.left + rect.width / 2), 
                        y: Math.round(rect.top + rect.height / 2),
                        text: text
                    };
                    id++;
                }
            });
            return JSON.stringify(map);
        }";

        var jsonResult = await page.EvaluateAsync<string>(script);
        
        var coordinateMap = new Dictionary<int, (int X, int Y)>();
        var textMappingLines = new List<string>();
        
        if (!string.IsNullOrEmpty(jsonResult))
        {
            using var doc = JsonDocument.Parse(jsonResult);
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (int.TryParse(prop.Name, out int elementId))
                {
                    int x = prop.Value.GetProperty("x").GetInt32();
                    int y = prop.Value.GetProperty("y").GetInt32();
                    coordinateMap[elementId] = (x, y);

                    string text = prop.Value.TryGetProperty("text", out var textProp) ? textProp.GetString() ?? "" : "";
                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        textMappingLines.Add($"[{elementId}]: \"{text.Replace("\n", " ").Replace("\r", " ")}\"");
                    }
                }
            }
        }

        // Extremely strict truncation for local models with tiny context windows
        var safeTextMappingLines = textMappingLines.Take(40).ToList();
        if (textMappingLines.Count > 40) safeTextMappingLines.Add("...[TRUNCATED TO SAVE CONTEXT]");

        // 2. Take the screenshot with the bounding boxes visible
        var screenshotBytes = await page.ScreenshotAsync(new PageScreenshotOptions 
        { 
            FullPage = false 
        });
        string base64Image = Convert.ToBase64String(screenshotBytes);

        // 3. Define the cleanup action to remove the overlays
        Func<Task> cleanupAction = async () => 
        {
            await page.EvaluateAsync(@"() => {
                document.querySelectorAll('.som-overlay').forEach(el => el.remove());
            }");
        };

        // 4. Update the prompt to tell the AI to use elementId
        string promptAdditions = @"The screenshot has red bounding boxes over interactable elements, each labeled with a yellow ID number.
Respond STRICTLY in JSON format with the following schema:
{
  ""status"": ""continue"" | ""complete"" | ""stuck"",
  ""action"": ""click"" | ""fill"" | ""none"",
  ""elementId"": 0,
  ""textToFill"": """",
  ""reasoning"": ""Your thought process here""
}
If you need to interact with an element, provide its exact integer 'elementId'. Do NOT provide x and y coordinates.
If the form is submitted and the process is done, return status: 'complete'.
If you are stuck (e.g. captcha, unknown field), return status: 'stuck'.

--- TEXT MAPPING CHEAT SHEET ---
Use this mapping to know exactly what text belongs to which element ID:
" + string.Join("\n", safeTextMappingLines);

        return new PerceptionResult
        {
            Base64Screenshot = base64Image,
            SystemPromptAdditions = promptAdditions,
            CoordinateMap = coordinateMap,
            CleanupAction = cleanupAction
        };
    }
}
