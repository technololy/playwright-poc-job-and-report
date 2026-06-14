using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Agent.Core;

public class OpenAiCompatibleLlmProvider : ILlmProvider
{
    private readonly HttpClient _httpClient;
    private readonly string _modelName;

    public OpenAiCompatibleLlmProvider(string baseUrl, string apiKey, string modelName)
    {
        _httpClient = new HttpClient { BaseAddress = new Uri(baseUrl) };
        
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        }
        
        _modelName = modelName;
    }

    public async Task<string> AnalyzeScreenAsync(string systemPrompt, string base64Screenshot)
    {
        var payload = new
        {
            model = _modelName,
            messages = new object[]
            {
                new 
                {
                    role = "system",
                    content = systemPrompt
                },
                new
                {
                    role = "user",
                    content = new object[]
                    {
                        new { type = "text", text = "Analyze this screenshot based on the system prompt instructions." },
                        new { type = "image_url", image_url = new { url = $"data:image/png;base64,{base64Screenshot}" } }
                    }
                }
            },
            max_tokens = 500,
            options = new
            {
                num_ctx = 16384
            }
        };

        var jsonPayload = JsonSerializer.Serialize(payload);
        var content = new StringContent(jsonPayload, Encoding.UTF8, "application/json");

        var response = await _httpClient.PostAsync("chat/completions", content);
        if (!response.IsSuccessStatusCode)
        {
            string errorBody = await response.Content.ReadAsStringAsync();
            Console.WriteLine($"[LLM API ERROR]: {response.StatusCode}");
            Console.WriteLine($"[LLM API RESPONSE BODY]: {errorBody}");
            throw new HttpRequestException($"Response status code does not indicate success: {(int)response.StatusCode} ({response.StatusCode}). Body: {errorBody}");
        }

        var responseString = await response.Content.ReadAsStringAsync();
        
        using var jsonDoc = JsonDocument.Parse(responseString);
        var root = jsonDoc.RootElement;
        var messageContent = root.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString();

        return messageContent ?? string.Empty;
    }
}
