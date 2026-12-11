using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;

namespace SmartPension.Api.Services;

/// <summary>A chat model the assistant can call. Every provider gets the same banking-only rules from AssistantService.</summary>
public interface IChatAi
{
    /// <summary>Short name shown to the user, e.g. "gemini" or "groq".</summary>
    string Name { get; }
    bool IsConfigured { get; }
    /// <summary>Returns the model's text, or null when the call fails (the assistant then falls back to rule-based answers).</summary>
    Task<string?> GenerateAsync(string systemInstruction, string userMessage, CancellationToken ct = default);
}

/// <summary>Picks which AI the assistant uses: "Ai:Provider" = Gemini (default), Groq or OpenAI.</summary>
public class AiSettings
{
    public string Provider { get; set; } = "Gemini";
}

public class OpenAiCompatibleSettings
{
    public string ApiKey { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public string BaseUrl { get; set; } = string.Empty;
    /// <summary>Optional, for reasoning models such as openai/gpt-oss-120b on Groq: low | medium | high. Empty = not sent.</summary>
    public string? ReasoningEffort { get; set; }
    public int TimeoutSeconds { get; set; } = 20;
}

/// <summary>
/// Client for any OpenAI-style "chat/completions" API. Used for Groq (free tier) and OpenAI (paid).
/// The key stays on the server and is never logged.
/// </summary>
public class OpenAiCompatibleService(HttpClient http, string name, OpenAiCompatibleSettings s, ILogger logger) : IChatAi
{
    public string Name => name;
    public bool IsConfigured => !string.IsNullOrWhiteSpace(s.ApiKey) && !string.IsNullOrWhiteSpace(s.Model);

    public async Task<string?> GenerateAsync(string systemInstruction, string userMessage, CancellationToken ct = default)
    {
        if (!IsConfigured) return null;

        var body = new JsonObject
        {
            ["model"] = s.Model,
            ["messages"] = new JsonArray(
                new JsonObject { ["role"] = "system", ["content"] = systemInstruction },
                new JsonObject { ["role"] = "user", ["content"] = userMessage }),
            ["temperature"] = 0.3,
            // Reasoning models spend part of this budget thinking before they write the answer.
            ["max_completion_tokens"] = 2000
        };
        if (!string.IsNullOrWhiteSpace(s.ReasoningEffort)) body["reasoning_effort"] = s.ReasoningEffort.Trim().ToLowerInvariant();

        using var req = new HttpRequestMessage(HttpMethod.Post, s.BaseUrl.TrimEnd('/') + "/chat/completions")
        {
            Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json")
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", s.ApiKey);

        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(s.TimeoutSeconds, 5, 60)));
            using var res = await http.SendAsync(req, cts.Token);
            var json = await res.Content.ReadAsStringAsync(cts.Token);
            if (!res.IsSuccessStatusCode)
            {
                logger.LogWarning("{Provider} call failed: {Status} {Body}", name, (int)res.StatusCode, json.Length > 500 ? json[..500] : json);
                return null;
            }
            using var doc = JsonDocument.Parse(json);
            var text = doc.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString()?.Trim();
            return string.IsNullOrEmpty(text) ? null : text;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException
                                       or KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException)
        {
            logger.LogWarning(ex, "{Provider} call failed", name);
            return null;
        }
    }
}

public static class ChatAiRegistration
{
    /// <summary>Registers Gemini, Groq and OpenAI clients and resolves IChatAi from "Ai:Provider".</summary>
    public static IServiceCollection AddChatAi(this IServiceCollection services, IConfiguration config)
    {
        services.Configure<AiSettings>(config.GetSection("Ai"));
        services.Configure<GeminiSettings>(config.GetSection("Gemini"));
        services.AddHttpClient<GeminiService>();
        services.AddHttpClient("chat-ai");

        services.AddScoped<IChatAi>(sp =>
        {
            var provider = sp.GetRequiredService<IOptions<AiSettings>>().Value.Provider?.Trim().ToLowerInvariant();
            var http = sp.GetRequiredService<IHttpClientFactory>().CreateClient("chat-ai");
            var logger = sp.GetRequiredService<ILoggerFactory>().CreateLogger("SmartPension.Api.ChatAi");

            OpenAiCompatibleSettings Read(string section, string baseUrl, string model)
            {
                var s = config.GetSection(section).Get<OpenAiCompatibleSettings>() ?? new OpenAiCompatibleSettings();
                if (string.IsNullOrWhiteSpace(s.BaseUrl)) s.BaseUrl = baseUrl;
                if (string.IsNullOrWhiteSpace(s.Model)) s.Model = model;
                return s;
            }

            return provider switch
            {
                "groq" => new OpenAiCompatibleService(http, "groq",
                    Read("Groq", "https://api.groq.com/openai/v1", "openai/gpt-oss-120b"), logger),
                "openai" => new OpenAiCompatibleService(http, "openai",
                    Read("OpenAI", "https://api.openai.com/v1", "gpt-4.1-mini"), logger),
                _ => sp.GetRequiredService<GeminiService>()
            };
        });
        return services;
    }
}
