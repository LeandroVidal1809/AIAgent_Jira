using JiraTicketAgent.Worker.Agent;
using JiraTicketAgent.Worker.Jira;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace JiraTicketAgent.Worker;

/// <summary>
/// BackgroundService that runs the agent cycle every X minutes.
//  Registered in Program.cs as a hosted service.
// </summary>
public class TicketAgentWorker : BackgroundService
{
    private readonly TicketAgentOrchestrator _orchestrator;
    private readonly JiraPoller _poller;
    private readonly IConfiguration _config;
    private readonly ILogger<TicketAgentWorker> _logger;
    private readonly TimeSpan _interval;

    public TicketAgentWorker(
        TicketAgentOrchestrator orchestrator,
        JiraPoller poller,
        IConfiguration config,
        ILogger<TicketAgentWorker> logger)
    {
        _orchestrator = orchestrator;
        _poller       = poller;
        _config       = config;
        _logger       = logger;

        var minutes = int.Parse(config["Jira:PollingIntervalMinutes"] ?? "30");
        _interval   = TimeSpan.FromMinutes(minutes);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("╔══════════════════════════════════════════════╗");
        _logger.LogInformation("║       🤖  JIRA TICKET AGENT  STARTED         ║");
        _logger.LogInformation("╚══════════════════════════════════════════════╝");
        _logger.LogInformation("Polling interval: every {Minutes} minutes", _interval.TotalMinutes);
        _logger.LogInformation("Provider: {Provider}", _config["LLMProvider"] ?? "Claude");

        // Run immediately upon starting, then every X minutes
        while (!stoppingToken.IsCancellationRequested)
        {
            await RunCycleAsync(stoppingToken);

            _logger.LogInformation("Next run in {Minutes} minutes. Waiting...", _interval.TotalMinutes);
            await Task.Delay(_interval, stoppingToken);
        }
    }

    private async Task RunCycleAsync(CancellationToken ct)
    {
        _logger.LogInformation("▶ Starting polling cycle at {Time}", DateTime.Now.ToString("HH:mm:ss"));

        try
        {
            var tickets = await _poller.PollNewTicketsAsync();

            if (!tickets.Any())
            {
                _logger.LogInformation("No new unassigned tickets found.");
                return;
            }

            _logger.LogInformation("Found {Count} tickets to process", tickets.Count);

            var results = await _orchestrator.ProcessBatchAsync(tickets);

            // Mark as processed so they are not repeated in the next cycle
            foreach (var result in results.Where(r => r.Processed))
                _poller.MarkAsProcessed(result.TicketKey);
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("Polling cycle cancelled.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in polling cycle");
        }

        _logger.LogInformation("▶ Cycle complete at {Time}", DateTime.Now.ToString("HH:mm:ss"));
    }
}
