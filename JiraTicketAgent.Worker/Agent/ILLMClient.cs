namespace JiraTicketAgent.Worker.Agent;

/// <summary>
/// Common interface for any LLM provider.
/// You can switch from Claude to Copilot (or any other) without touching the rest of the code.
/// </summary>
public interface ILLMClient
{
    Task<string> SendAsync(string systemPrompt, string userMessage, int maxTokens = 1024);
    string ProviderName { get; }
}
