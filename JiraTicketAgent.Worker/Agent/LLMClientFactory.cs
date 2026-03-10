using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace JiraTicketAgent.Worker.Agent;

/// <summary>
/// Factory that decides which LLM client to use based on appsettings.json
///
/// To change the provider, simply change the following in appsettings.json:
/// "LLMProvider": "Claude" → use ClaudeClient
/// "LLMProvider": "Copilot" → use CopilotClient
/// </summary>
public static class LLMClientFactory
{
    public static ILLMClient Create(IServiceProvider services)
    {
        var config   = services.GetRequiredService<IConfiguration>();
        var provider = config["LLMProvider"] ?? "Claude";

        return provider.ToLower() switch
        {
            "claude"    => new ClaudeClient(config,  services.GetRequiredService<ILogger<ClaudeClient>>()),
            "copilot"   => new CopilotClient(config, services.GetRequiredService<ILogger<CopilotClient>>()),
            _ => throw new InvalidOperationException($"LLMProvider unknown: '{provider}'. use 'Claude' o 'Copilot'.")
        };
    }
}
