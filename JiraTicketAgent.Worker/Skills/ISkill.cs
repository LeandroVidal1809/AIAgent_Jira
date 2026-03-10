using JiraTicketAgent.Worker.Models;

namespace JiraTicketAgent.Worker.Skills;

/// <summary>
/// Base interface for all agent skills.
/// Each skill does ONE thing well: validate, comment, change state, etc.
/// The Orchestrator combines them based on the result of each one.
/// </summary>
public interface ISkill
{
    string Name { get; }
    string Description { get; }
}

/// <summary>
/// A skill that analyzes a ticket and returns a result.
/// </summary>
public interface IAnalysisSkill : ISkill
{
    Task<ValidationResult> ExecuteAsync(JiraTicket ticket, ProjectConfig config);
}

/// <summary>
/// A skill that performs an action on a ticket in Jira.
/// </summary>
public interface IActionSkill : ISkill
{
    Task<bool> ExecuteAsync(JiraTicket ticket, ValidationResult result, ProjectConfig config);
}
