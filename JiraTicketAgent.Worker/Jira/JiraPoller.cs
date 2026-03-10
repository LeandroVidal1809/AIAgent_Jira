using JiraTicketAgent.Worker.Models;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace JiraTicketAgent.Worker.Jira;

/// <summary>
/// It is responsible for searching for new, unassigned tickets in Jira.
///  It maintains a record of already processed tickets to avoid duplication.
/// </summary>
public class JiraPoller
{
    private readonly JiraClient _jira;
    private readonly IConfiguration _config;
    private readonly ILogger<JiraPoller> _logger;

    // Tickets already processed in this session (in production this would go to a database or cache)
    private readonly HashSet<string> _processedKeys = new();

    public JiraPoller(JiraClient jira, IConfiguration config, ILogger<JiraPoller> logger)
    {
        _jira   = jira;
        _config = config;
        _logger = logger;
    }

    public async Task<List<JiraTicket>> PollNewTicketsAsync()
    {
        var maxResults = int.Parse(_config["Jira:MaxTicketsPerRun"] ?? "20");

        _logger.LogInformation("Polling Jira for unassigned tickets (max {Max})...", maxResults);

        var tickets = await _jira.GetUnassignedTicketsAsync(maxResults);

        var newTickets = tickets
            .Where(t => !_processedKeys.Contains(t.Key))
            .ToList();

        _logger.LogInformation(
            "Found {Total} unassigned tickets, {New} are new",
            tickets.Count, newTickets.Count);

        return newTickets;
    }

    public void MarkAsProcessed(string ticketKey)
    {
        _processedKeys.Add(ticketKey);
        _logger.LogDebug("Marked {Key} as processed", ticketKey);
    }

    public bool IsProcessed(string ticketKey) => _processedKeys.Contains(ticketKey);
}
