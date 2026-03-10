using JiraTicketAgent.Worker.Jira;
using JiraTicketAgent.Worker.Models;
using Microsoft.Extensions.Logging;

namespace JiraTicketAgent.Worker.Skills;

/// <summary>
/// Changes the ticket status based on the analysis results.
// - Incomplete → StatusIncomplete (e.g., "Waiting for customer")
/// - Complete → StatusReady (e.g., "In Progress")
/// Status names are configured per project in appsettings.json
/// </summary>
public class JiraStatusSkill : IActionSkill
{
    private readonly IJiraClient _jira;
    private readonly ILogger<JiraStatusSkill> _logger;

    public string Name => "JiraStatusSkill";
    public string Description => "The ticket status changes according to the analysis results.";

    public JiraStatusSkill(IJiraClient jira, ILogger<JiraStatusSkill> logger)
    {
        _jira = jira;
        _logger = logger;
    }

    public async Task<bool> ExecuteAsync(JiraTicket ticket, ValidationResult result, ProjectConfig config)
    {
        var targetStatus = result.IsComplete
            ? config.StatusReady
            : config.StatusIncomplete;

        _logger.LogInformation(
            "[{Skill}] Transitioning {Key} to '{Status}' (complete={Complete})",
            Name, ticket.Key, targetStatus, result.IsComplete);

        // No mover si ya está en el estado correcto
        if (string.Equals(ticket.Status, targetStatus, StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogDebug("[{Skill}] {Key} already in '{Status}', skipping", Name, ticket.Key, targetStatus);
            return true;
        }

        var success = await _jira.TransitionTicketAsync(ticket.Key, targetStatus);

        if (success)
            _logger.LogInformation("[{Skill}] {Key} moved to '{Status}'", Name, ticket.Key, targetStatus);
        else
            _logger.LogWarning("[{Skill}] Could not move {Key} to '{Status}' — transition may not exist", Name, ticket.Key, targetStatus);

        return success;
    }
}