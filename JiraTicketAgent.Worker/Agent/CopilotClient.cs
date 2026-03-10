using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace JiraTicketAgent.Worker.Agent;

/// <summary>
/// Client for GitHub Copilot via Azure OpenAI.
///
/// REQUIREMENTS:
/// - Azure OpenAI resource with a GPT-4o or GPT-4o-mini deployment
/// - OR GitHub Copilot API (requires GitHub Copilot Enterprise)
///
/// Configuration in appsettings.json → "Copilot" section:
/// {
/// "Copilot": {
/// "Endpoint": "https://YOUR-RESOURCE.openai.azure.com",
/// "ApiKey": "YOUR_AZURE_OPENAI_KEY",
/// "DeploymentId": "gpt-4o-mini", ← your deployment name
/// "ApiVersion": "2024-02-01"
/// }
/// }
///
/// ALTERNATIVE — if you use GitHub Copilot API directly:
/// {
/// "Copilot": {
/// "Endpoint": "https://api.githubcopilot.com",
/// "ApiKey": "YOUR_GITHUB_TOKEN",
/// "DeploymentId": "gpt-4o",
/// "ApiVersion": "" ← empty for GitHub Copilot API
/// }
/// }
/// </summary>
public class CopilotClient : ILLMClient
{
    private readonly HttpClient _http;
    private readonly string _endpoint;
    private readonly string _deploymentId;
    private readonly string? _apiVersion;
    private readonly ILogger<CopilotClient> _logger;

    public string ProviderName => "GitHub Copilot / Azure OpenAI";

    public CopilotClient(IConfiguration config, ILogger<CopilotClient> logger)
    {
        _logger       = logger;
        _endpoint     = config["Copilot:Endpoint"]?.TrimEnd('/')
                        ?? throw new InvalidOperationException("missing Copilot:Endpoint in appsettings.json");
        _deploymentId = config["Copilot:DeploymentId"] ?? "gpt-4o-mini";
        _apiVersion   = config["Copilot:ApiVersion"];

        var apiKey = config["Copilot:ApiKey"]
                     ?? throw new InvalidOperationException("Falta Copilot:ApiKey en appsettings.json");

        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(120) };
        _http.DefaultRequestHeaders.Add("api-key", apiKey);

        // GitHub Copilot API usa Authorization Bearer en lugar de api-key
        if (_endpoint.Contains("githubcopilot.com"))
        {
            _http.DefaultRequestHeaders.Remove("api-key");
            _http.DefaultRequestHeaders.Add("Authorization", $"Bearer {apiKey}");
            _http.DefaultRequestHeaders.Add("Copilot-Integration-Id", "vscode-chat");
            _http.DefaultRequestHeaders.Add("Editor-Version", "vscode/1.85.0");
        }
    }

    public async Task<string> SendAsync(string systemPrompt, string userMessage, int maxTokens = 1024)
    {
        var url = BuildUrl();

        var body = JsonSerializer.Serialize(new
        {
            model       = _deploymentId,
            max_tokens  = maxTokens,
            temperature = 0.1,   // bajo para respuestas más deterministas
            messages    = new[]
            {
                new { role = "system", content = systemPrompt },
                new { role = "user",   content = userMessage  }
            }
        });

        var content  = new StringContent(body, Encoding.UTF8, "application/json");
        var response = await _http.PostAsync(url, content);
        var json     = await response.Content.ReadAsStringAsync();

        if ((int)response.StatusCode == 429)
        {
            _logger.LogWarning("Copilot rate limit. trying again in 10s...");
            await Task.Delay(TimeSpan.FromSeconds(10));

            content  = new StringContent(body, Encoding.UTF8, "application/json");
            response = await _http.PostAsync(url, content);
            json     = await response.Content.ReadAsStringAsync();
        }

        if (!response.IsSuccessStatusCode)
            throw new Exception($"Copilot API error {response.StatusCode}: {json}");

        using var doc = JsonDocument.Parse(json);
        return doc.RootElement
                  .GetProperty("choices")[0]
                  .GetProperty("message")
                  .GetProperty("content")
                  .GetString()!;
    }

    private string BuildUrl()
    {
        // Azure OpenAI: /openai/deployments/{deployment}/chat/completions?api-version=...
        if (_endpoint.Contains("openai.azure.com"))
            return $"{_endpoint}/openai/deployments/{_deploymentId}/chat/completions?api-version={_apiVersion ?? "2024-02-01"}";

        // GitHub Copilot API
        if (_endpoint.Contains("githubcopilot.com"))
            return $"{_endpoint}/chat/completions";

        // OpenAI estándar / compatible
        return $"{_endpoint}/v1/chat/completions";
    }
}
