using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace JiraTicketAgent.Worker.Agent;

/// <summary>
/// Client for Claude (Anthropic).
/// Configuration in appsettings.json → "Claude" section
/// </summary>
public class ClaudeClient : ILLMClient
{
    private readonly HttpClient _http;
    private readonly string _model;
    private readonly ILogger<ClaudeClient> _logger;
    private const string BaseUrl = "https://api.anthropic.com/v1/messages";
    private static readonly int[] RetryDelays = [5, 15, 30];

    public string ProviderName => "Anthropic Claude";

    public ClaudeClient(IConfiguration config, ILogger<ClaudeClient> logger)
    {
        _logger = logger;
        _model  = config["Claude:Model"] ?? "claude-haiku-4-5-20251001";

        var apiKey = config["Claude:ApiKey"]
                     ?? throw new InvalidOperationException("missing Claude:ApiKey in appsettings.json");

        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(120) };
        _http.DefaultRequestHeaders.Add("x-api-key", apiKey);
        _http.DefaultRequestHeaders.Add("anthropic-version", "2023-06-01");
    }

    public async Task<string> SendAsync(string systemPrompt, string userMessage, int maxTokens = 1024)
    {
        var body = JsonSerializer.Serialize(new
        {
            model      = _model,
            max_tokens = maxTokens,
            system     = systemPrompt,
            messages   = new[] { new { role = "user", content = userMessage } }
        });

        for (int attempt = 0; attempt <= RetryDelays.Length; attempt++)
        {
            var content  = new StringContent(body, Encoding.UTF8, "application/json");
            var response = await _http.PostAsync(BaseUrl, content);
            var json     = await response.Content.ReadAsStringAsync();

            // 529 overloaded → esperar y reintentar
            if ((int)response.StatusCode == 529 || json.Contains("overloaded_error"))
            {
                if (attempt == RetryDelays.Length)
                    throw new Exception("Claude overloaded..");

                var wait = RetryDelays[attempt];
                _logger.LogWarning("Claude overloaded. Retrying at {Wait}s ({Attempt}/{Max})", wait, attempt + 1, RetryDelays.Length);
                await Task.Delay(TimeSpan.FromSeconds(wait));
                continue;
            }

            if (!response.IsSuccessStatusCode)
                throw new Exception($"Claude API error {response.StatusCode}: {json}");

            using var doc = JsonDocument.Parse(json);
            return doc.RootElement
                      .GetProperty("content")[0]
                      .GetProperty("text")
                      .GetString()!;
        }

        throw new Exception("error in Claude.");
    }
}
