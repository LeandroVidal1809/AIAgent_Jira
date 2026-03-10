using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using JiraTicketAgent.Worker.Models;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace JiraTicketAgent.Worker.Jira;

public class JiraClient : IJiraClient
{
    private readonly HttpClient _http;
    private readonly string _baseUrl;
    private readonly ILogger<JiraClient> _logger;

    public JiraClient(IConfiguration config, ILogger<JiraClient> logger)
    {
        _logger = logger;
        _baseUrl = config["Jira:BaseUrl"]!.TrimEnd('/');

        var email = config["Jira:Email"]!;
        var apiToken = config["Jira:ApiToken"]!;
        var credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{email}:{apiToken}"));

        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        _http.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Basic", credentials);
        _http.DefaultRequestHeaders.Accept.Add(
            new MediaTypeWithQualityHeaderValue("application/json"));
    }

    // ── Search for unassigned tickets ────────────────────────
    public async Task<List<JiraTicket>> GetUnassignedTicketsAsync(int maxResults = 20)
    {
        // JQL: Unassigned SD tickets, created in the last 24 hours, sorted by date
        var jql = "project in (SD) AND assignee is EMPTY AND created >= -24h ORDER BY created DESC";
        var url = $"{_baseUrl}/rest/api/3/search?jql={Uri.EscapeDataString(jql)}&maxResults={maxResults}&fields=summary,description,status,assignee,reporter,project,attachment,created";

        var response = await _http.GetAsync(url);
        var json = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogError("Jira search failed: {Status} {Body}", response.StatusCode, json);
            return [];
        }

        return ParseTickets(json);
    }

    // ── Get a ticket by key ─────────────────────────
    public async Task<JiraTicket?> GetTicketAsync(string ticketKey)
    {
        var url = $"{_baseUrl}/rest/api/3/issue/{ticketKey}?fields=summary,description,status,assignee,reporter,project,attachment,created";
        var response = await _http.GetAsync(url);
        var json = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogError("Jira get ticket failed: {Key} {Status}", ticketKey, response.StatusCode);
            return null;
        }

        using var doc = JsonDocument.Parse(json);
        return ParseSingleTicket(doc.RootElement);
    }

    // ── comment a ticket ─────────────────────────────
    public async Task<bool> AddCommentAsync(string ticketKey, string comment)
    {
        var url = $"{_baseUrl}/rest/api/3/issue/{ticketKey}/comment";
        var body = JsonSerializer.Serialize(new
        {
            body = new
            {
                type = "doc",
                version = 1,
                content = new[]
                {
                    new
                    {
                        type    = "paragraph",
                        content = new[] { new { type = "text", text = comment } }
                    }
                }
            }
        });

        var content = new StringContent(body, Encoding.UTF8, "application/json");
        var response = await _http.PostAsync(url, content);

        if (!response.IsSuccessStatusCode)
        {
            var error = await response.Content.ReadAsStringAsync();
            _logger.LogError("Failed to add comment to {Key}: {Error}", ticketKey, error);
            return false;
        }

        _logger.LogInformation("Comment added to {Key}", ticketKey);
        return true;
    }

    // ── change status of the ticket───────────────────────
    public async Task<bool> TransitionTicketAsync(string ticketKey, string targetStatusName)
    {
        // 1. Get the available transitions
        var transUrl = $"{_baseUrl}/rest/api/3/issue/{ticketKey}/transitions";
        var transResp = await _http.GetAsync(transUrl);
        var transJson = await transResp.Content.ReadAsStringAsync();

        if (!transResp.IsSuccessStatusCode)
        {
            _logger.LogError("Failed to get transitions for {Key}", ticketKey);
            return false;
        }

        // 2. Find the transition ID that matches the name
        using var doc = JsonDocument.Parse(transJson);
        var transitions = doc.RootElement.GetProperty("transitions");
        string? transitionId = null;

        foreach (var t in transitions.EnumerateArray())
        {
            var name = t.GetProperty("to").GetProperty("name").GetString() ?? "";
            if (string.Equals(name, targetStatusName, StringComparison.OrdinalIgnoreCase))
            {
                transitionId = t.GetProperty("id").GetString();
                break;
            }
        }

        if (transitionId == null)
        {
            _logger.LogWarning("Transition to '{Status}' not found for {Key}", targetStatusName, ticketKey);
            return false;
        }

        // 3. Apply the transition
        var body = JsonSerializer.Serialize(new { transition = new { id = transitionId } });
        var content = new StringContent(body, Encoding.UTF8, "application/json");
        var resp = await _http.PostAsync($"{_baseUrl}/rest/api/3/issue/{ticketKey}/transitions", content);

        _logger.LogInformation("Ticket {Key} transitioned to '{Status}'", ticketKey, targetStatusName);
        return resp.IsSuccessStatusCode;
    }

    // ── Parsers ───────────────────────────────────────────
    private List<JiraTicket> ParseTickets(string json)
    {
        var result = new List<JiraTicket>();
        using var doc = JsonDocument.Parse(json);

        foreach (var issue in doc.RootElement.GetProperty("issues").EnumerateArray())
            result.Add(ParseSingleTicket(issue));

        return result;
    }

    private JiraTicket ParseSingleTicket(JsonElement issue)
    {
        var fields = issue.GetProperty("fields");
        var key = issue.GetProperty("key").GetString()!;
        var summary = fields.GetProperty("summary").GetString() ?? "";
        var description = ExtractDescription(fields);
        var status = fields.GetProperty("status").GetProperty("name").GetString() ?? "";
        var project = fields.GetProperty("project").GetProperty("key").GetString() ?? "";
        var reporter = fields.GetProperty("reporter").GetProperty("displayName").GetString() ?? "";
        var created = DateTime.Parse(fields.GetProperty("created").GetString()!);

        string? assignee = null;
        if (fields.TryGetProperty("assignee", out var assigneeProp) && assigneeProp.ValueKind != JsonValueKind.Null)
            assignee = assigneeProp.GetProperty("displayName").GetString();

        var attachments = new List<JiraAttachment>();
        if (fields.TryGetProperty("attachment", out var attachProp))
        {
            foreach (var att in attachProp.EnumerateArray())
            {
                attachments.Add(new JiraAttachment(
                    Id: att.GetProperty("id").GetString()!,
                    Filename: att.GetProperty("filename").GetString()!,
                    MimeType: att.GetProperty("mimeType").GetString()!,
                    Url: att.GetProperty("content").GetString()!
                ));
            }
        }

        return new JiraTicket(key, summary, description, status, assignee, reporter, project, attachments, created);
    }

    // Jira uses Atlassian Document Format (ADF), we convert it to plain text
    private string ExtractDescription(JsonElement fields)
    {
        if (!fields.TryGetProperty("description", out var desc) || desc.ValueKind == JsonValueKind.Null)
            return "";

        var sb = new StringBuilder();
        ExtractTextFromAdf(desc, sb);
        return sb.ToString().Trim();
    }

    private void ExtractTextFromAdf(JsonElement node, StringBuilder sb)
    {
        if (node.TryGetProperty("text", out var text))
        {
            sb.Append(text.GetString());
            return;
        }
        if (node.TryGetProperty("content", out var content))
        {
            foreach (var child in content.EnumerateArray())
            {
                ExtractTextFromAdf(child, sb);
                sb.Append(' ');
            }
        }
    }
}