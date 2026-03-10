using JiraTicketAgent.Worker.Config;
using JiraTicketAgent.Worker.Models;
using JiraTicketAgent.Worker.Skills;
using Microsoft.Extensions.Logging;

namespace JiraTicketAgent.Worker.Agent;

/// <summary>
/// Coordinates the execution of all skills for a ticket.
/// Flow:
/// 1. Get project configuration
/// 2. ValidationSkill → Is there enough information?
/// 3. JiraCommentSkill → Post result
/// 4. JiraStatusSkill → Move to the correct status
/// </summary>
public class TicketAgentOrchestrator
{
    private readonly ValidationSkill _validationSkill;
    private readonly JiraCommentSkill _commentSkill;
    private readonly JiraStatusSkill _statusSkill;
    private readonly ProjectConfigLoader _configLoader;
    private readonly ILogger<TicketAgentOrchestrator> _logger;

    public TicketAgentOrchestrator(
        ValidationSkill validationSkill,
        JiraCommentSkill commentSkill,
        JiraStatusSkill statusSkill,
        ProjectConfigLoader configLoader,
        ILogger<TicketAgentOrchestrator> logger)
    {
        _validationSkill = validationSkill;
        _commentSkill    = commentSkill;
        _statusSkill     = statusSkill;
        _configLoader    = configLoader;
        _logger          = logger;
    }

    public async Task<TicketProcessResult> ProcessAsync(JiraTicket ticket)
    {
        _logger.LogInformation("━━━ Processing {Key}: {Summary}", ticket.Key, ticket.Summary);

        try
        {
            // 1. Obtener configuración del proyecto
            var config = _configLoader.GetConfig(ticket.Project);

            if (!_configLoader.HasConfig(ticket.Project))
                _logger.LogWarning("No config found for project '{Project}', using defaults", ticket.Project);

            // 2. Analizar el ticket con el LLM
            var validation = await _validationSkill.ExecuteAsync(ticket, config);

            LogValidationSummary(ticket.Key, validation);

            // 3. Postear comentario en Jira
            await _commentSkill.ExecuteAsync(ticket, validation, config);

            // 4. Cambiar estado del ticket
            await _statusSkill.ExecuteAsync(ticket, validation, config);

            return new TicketProcessResult(
                TicketKey:  ticket.Key,
                Processed:  true,
                Validation: validation,
                Error:      null
            );
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error processing ticket {Key}", ticket.Key);
            return new TicketProcessResult(
                TicketKey:  ticket.Key,
                Processed:  false,
                Validation: null,
                Error:      ex.Message
            );
        }
    }

    public async Task<List<TicketProcessResult>> ProcessBatchAsync(List<JiraTicket> tickets)
    {
        var results = new List<TicketProcessResult>();

        _logger.LogInformation("Processing batch of {Count} tickets", tickets.Count);

        foreach (var ticket in tickets)
        {
            var result = await ProcessAsync(ticket);
            results.Add(result);

            // Pequeña pausa entre tickets para no saturar las APIs
            await Task.Delay(TimeSpan.FromSeconds(2));
        }

        LogBatchSummary(results);
        return results;
    }

    private void LogValidationSummary(string key, ValidationResult v)
    {
        var status = v.IsComplete ? "✅ COMPLETE" : "⚠️  INCOMPLETE";
        _logger.LogInformation(
            "{Key} → {Status} | Missing: [{Missing}] | Confidence: {Score}%",
            key, status,
            string.Join(", ", v.MissingFields.DefaultIfEmpty("none")),
            v.ConfidenceScore);
    }

    private void LogBatchSummary(List<TicketProcessResult> results)
    {
        var processed  = results.Count(r => r.Processed);
        var complete   = results.Count(r => r.Validation?.IsComplete == true);
        var incomplete = results.Count(r => r.Validation?.IsComplete == false);
        var errors     = results.Count(r => !r.Processed);

        _logger.LogInformation(
            "━━━ Batch done: {Processed} processed | {Complete} complete | {Incomplete} incomplete | {Errors} errors",
            processed, complete, incomplete, errors);
    }
}
