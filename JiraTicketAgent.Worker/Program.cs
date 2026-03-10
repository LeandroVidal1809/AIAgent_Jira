using JiraTicketAgent.Worker;
using JiraTicketAgent.Worker.Agent;
using JiraTicketAgent.Worker.Config;
using JiraTicketAgent.Worker.Jira;
using JiraTicketAgent.Worker.Skills;

var builder = Host.CreateApplicationBuilder(args);

// ── Configuration ─────────────────────────────────────────
builder.Services.AddSingleton<ProjectConfigLoader>();

// ── Jira ──────────────────────────────────────────────────
builder.Services.AddSingleton<IJiraClient, JiraClient>();
builder.Services.AddSingleton<JiraPoller>();

// ── LLM Client (Claude o Copilot según appsettings) ──────
builder.Services.AddSingleton<ILLMClient>(sp => LLMClientFactory.Create(sp));

// ── Skills ────────────────────────────────────────────────
builder.Services.AddSingleton<ValidationSkill>();
builder.Services.AddSingleton<JiraCommentSkill>();
builder.Services.AddSingleton<JiraStatusSkill>();

// ── Orchestrator ──────────────────────────────────────────
builder.Services.AddSingleton<TicketAgentOrchestrator>();

// ── Worker (BackgroundService) ────────────────────────────
builder.Services.AddHostedService<TicketAgentWorker>();

var host = builder.Build();

// Log which LLM provider is being used at startup
var llm = host.Services.GetRequiredService<ILLMClient>();
var logger = host.Services.GetRequiredService<ILogger<Program>>();
logger.LogInformation("LLM Provider: {Provider}", llm.ProviderName);

await host.RunAsync();