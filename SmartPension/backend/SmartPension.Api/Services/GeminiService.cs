using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;

namespace SmartPension.Api.Services;

public class GeminiSettings
{
    /// <summary>Google AI Studio key. Set it with the Gemini__ApiKey environment variable or appsettings.Local.json, never in Git.</summary>
    public string ApiKey { get; set; } = string.Empty;
    public string Model { get; set; } = "gemini-2.5-flash";
    public int TimeoutSeconds { get; set; } = 20;
    /// <summary>Gemini 2.5 models "think" before answering and those tokens count against maxOutputTokens.
    /// 0 turns thinking off so short chat answers are never cut to nothing. Set to -1 to leave the model default.</summary>
    public int ThinkingBudget { get; set; } = 0;
}

/// <summary>Thin client for the Gemini generateContent REST endpoint. The key stays on the server.</summary>
public class GeminiService(HttpClient http, IOptions<GeminiSettings> options, ILogger<GeminiService> logger) : IChatAi
{
    public string Name => "gemini";
    public const string OffTopic = "OFF_TOPIC";
    private readonly GeminiSettings _s = options.Value;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_s.ApiKey);

    /// <summary>Returns the model's text, or null when the call fails (the caller then falls back to the rule-based answer).</summary>
    public async Task<string?> GenerateAsync(string systemInstruction, string userMessage, CancellationToken ct = default)
    {
        if (!IsConfigured) return null;

        var generationConfig = new JsonObject
        {
            ["temperature"] = 0.3,
            ["maxOutputTokens"] = 2000
        };
        if (_s.ThinkingBudget >= 0)
            generationConfig["thinkingConfig"] = new JsonObject { ["thinkingBudget"] = _s.ThinkingBudget };

        var body = new JsonObject
        {
            ["systemInstruction"] = new JsonObject { ["parts"] = new JsonArray(new JsonObject { ["text"] = systemInstruction }) },
            ["contents"] = new JsonArray(new JsonObject
            {
                ["role"] = "user",
                ["parts"] = new JsonArray(new JsonObject { ["text"] = userMessage })
            }),
            ["generationConfig"] = generationConfig
        };

        var url = $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(_s.Model)}:generateContent";
        using var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json")
        };
        req.Headers.Add("x-goog-api-key", _s.ApiKey);
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(_s.TimeoutSeconds, 5, 60)));
            using var res = await http.SendAsync(req, cts.Token);
            var json = await res.Content.ReadAsStringAsync(cts.Token);
            if (!res.IsSuccessStatusCode)
            {
                // Log the status and Google's error text, never the key.
                logger.LogWarning("Gemini call failed: {Status} {Body}", (int)res.StatusCode, Truncate(json, 500));
                return null;
            }

            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("candidates", out var candidates) || candidates.GetArrayLength() == 0)
            {
                logger.LogWarning("Gemini returned no candidates: {Body}", Truncate(json, 500));
                return null;
            }
            var sb = new StringBuilder();
            if (candidates[0].TryGetProperty("content", out var content) && content.TryGetProperty("parts", out var parts))
                foreach (var part in parts.EnumerateArray())
                    if (part.TryGetProperty("text", out var text) && !(part.TryGetProperty("thought", out var th) && th.GetBoolean()))
                        sb.Append(text.GetString());
            var result = sb.ToString().Trim();
            return result.Length == 0 ? null : result;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            logger.LogWarning(ex, "Gemini call failed");
            return null;
        }
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max] + "…";
}
