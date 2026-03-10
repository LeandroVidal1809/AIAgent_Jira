using JiraTicketAgent.Worker.Models;

namespace JiraTicketAgent.Worker.Jira;

/// <summary>
/// JiraClient interface. Necessary to be able to mock in unit tests
/// without depending on the concrete constructor or a real connection to Jira.
// </summary>
public interface IJiraClient
{
    Task<List<JiraTicket>> GetUnassignedTicketsAsync(int maxResults = 20);
    Task<bool> AddCommentAsync(string ticketKey, string commentText);
    Task<bool> TransitionTicketAsync(string ticketKey, string targetStatusName);
}
