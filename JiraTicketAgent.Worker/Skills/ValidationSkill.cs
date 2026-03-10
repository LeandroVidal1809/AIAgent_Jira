using System.Text.Json;
using JiraTicketAgent.Worker.Agent;
using JiraTicketAgent.Worker.Models;
using Microsoft.Extensions.Logging;

namespace JiraTicketAgent.Worker.Skills;

/// <summary>
/// Skill principal: usa el LLM para analizar si el ticket tiene
/// toda la información necesaria para que un programador lo pueda trabajar.
/// </summary>
public class ValidationSkill : IAnalysisSkill
{
    private readonly ILLMClient _llm;
    private readonly ILogger<ValidationSkill> _logger;

    public string Name => "ValidationSkill";
    public string Description => "Check if the ticket has the minimum required information";

    public ValidationSkill(ILLMClient llm, ILogger<ValidationSkill> logger)
    {
        _llm = llm;
        _logger = logger;
    }

    public async Task<ValidationResult> ExecuteAsync(JiraTicket ticket, ProjectConfig config)
    {
        _logger.LogInformation("[{Skill}] Analyzing ticket {Key}", Name, ticket.Key);

        var systemPrompt = BuildSystemPrompt(config);
        var userPrompt = BuildUserPrompt(ticket, config);

        string raw;
        try
        {
            raw = await _llm.SendAsync(systemPrompt, userPrompt, maxTokens: 1024);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "LLM call failed for ticket {Key}", ticket.Key);
            return FallbackResult(ticket, "LLM unavailable");
        }

        if (TryParseResult(raw, out var result))
        {
            _logger.LogInformation(
                "[{Skill}] Ticket {Key}: complete={Complete}, missing={Missing}",
                Name, ticket.Key, result!.IsComplete, string.Join(", ", result.MissingFields));
            return result!;
        }

        _logger.LogWarning("[{Skill}] Invalid JSON response for {Key}, using fallback", Name, ticket.Key);
        return FallbackResult(ticket, "Could not parse LLM response");
    }

    // ── System prompt: rol estricto + esquema JSON ────────
    private string BuildSystemPrompt(ProjectConfig config) => $$"""
        You are a Jira ticket quality analyst for project "{{config.ProjectName}}".
        Your ONLY job is to check if a service desk ticket has enough information
        for a developer to start working on it.

        REQUIRED FIELDS TO CHECK: {{string.Join(", ", config.RequiredFields)}}

        PROJECT-SPECIFIC INSTRUCTIONS:
        {{config.CustomInstructions ?? "Apply standard validation."}}

        FIELD DEFINITIONS:
        - description: The ticket has a clear explanation of what the problem is (not just a title)
        - screenshot: There is at least one image attachment showing the problem
        - url: The URL where the problem occurs is mentioned
        - steps_to_reproduce: Clear steps are provided to reproduce the issue
        - environment: The environment is mentioned (production, staging, dev, or browser/OS info)
        - user_affected: The affected user or users are identified

        RULES:
        1. Respond ONLY with valid JSON. No markdown, no explanation outside the JSON.
        2. Base your analysis ONLY on what is explicitly present in the ticket.
        3. Do not assume information that is not clearly stated.
        4. The "commentForReporter" must be written in a friendly, professional tone.
        5. If fields are missing, list them clearly and ask for them politely.
        6. If the ticket is complete, congratulate briefly and say it's ready for the team.

        JSON SCHEMA:
        {
          "isComplete": true|false,
          "presentFields": ["list of required fields that ARE present"],
          "missingFields": ["list of required fields that are MISSING"],
          "summary": "one sentence summary of the analysis",
          "confidenceScore": 0-100,
          "commentForReporter": "the full comment to post in Jira, written in the ticket's language"
        }
        """;

    // ── User prompt: contexto real del ticket ─────────────
    private string BuildUserPrompt(JiraTicket ticket, ProjectConfig config)
    {
        var hasAttachments = ticket.Attachments.Any();
        var imageAttachments = ticket.Attachments
            .Where(a => a.MimeType.StartsWith("image/"))
            .ToList();

        return $"""
            Analyze this Jira ticket and return the JSON validation result.

            TICKET KEY: {ticket.Key}
            PROJECT: {ticket.Project}
            REPORTER: {ticket.Reporter}
            CREATED: {ticket.Created:yyyy-MM-dd HH:mm}

            TITLE:
            {ticket.Summary}

            DESCRIPTION:
            {(string.IsNullOrWhiteSpace(ticket.Description) ? "[NO DESCRIPTION PROVIDED]" : ticket.Description)}

            ATTACHMENTS: {(hasAttachments ? $"{ticket.Attachments.Count} file(s) attached" : "No attachments")}
            IMAGE ATTACHMENTS: {(imageAttachments.Any() ? $"{imageAttachments.Count} image(s): {string.Join(", ", imageAttachments.Select(a => a.Filename))}" : "No images")}

            REQUIRED FIELDS FOR THIS PROJECT: {string.Join(", ", config.RequiredFields)}

            Return ONLY the JSON.
            """;
    }

    private bool TryParseResult(string raw, out ValidationResult? result)
    {
        result = null;
        try
        {
            var clean = raw.Trim();
            if (clean.StartsWith("```"))
            {
                var start = clean.IndexOf('\n') + 1;
                var end = clean.LastIndexOf("```");
                if (end > start) clean = clean[start..end].Trim();
            }

            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            var dto = JsonSerializer.Deserialize<ValidationResultDto>(clean, options);

            if (dto == null) return false;

            result = new ValidationResult(
                IsComplete: dto.IsComplete,
                MissingFields: dto.MissingFields ?? [],
                PresentFields: dto.PresentFields ?? [],
                Summary: dto.Summary ?? "",
                CommentForReporter: dto.CommentForReporter ?? "",
                ConfidenceScore: dto.ConfidenceScore
            );
            return true;
        }
        catch
        {
            return false;
        }
    }

    private ValidationResult FallbackResult(JiraTicket ticket, string reason) => new(
        IsComplete: false,
        MissingFields: ["analysis_failed"],
        PresentFields: [],
        Summary: $"Validation failed: {reason}",
        CommentForReporter: $"⚠️ The automatic analysis of this ticket could not be completed ({reason}). A team member will review it manually.",
        ConfidenceScore: 0
    );

    // DTO para deserializar la respuesta del LLM
    private class ValidationResultDto
    {
        public bool IsComplete { get; set; }
        public List<string>? PresentFields { get; set; }
        public List<string>? MissingFields { get; set; }
        public string? Summary { get; set; }
        public int ConfidenceScore { get; set; }
        public string? CommentForReporter { get; set; }
    }
}