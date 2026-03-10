using JiraTicketAgent.Worker.Models;

namespace JiraTicketAgent.Tests;

/// <summary>
/// Builders and fixtures shared among all tests.
/// We use the Builder pattern to construct domain objects in a readable way.
/// </summary>
public static class TestHelpers
{
    // ── ProjectConfig builders ────────────────────────────

    public static ProjectConfig StrictProjectConfig() => new(
        ProjectKey:         "SD",
        ProjectName:        "Service Desk",
        RequiredFields:     ["description", "screenshot", "url", "steps_to_reproduce", "environment"],
        CustomInstructions: "Be strict. All fields are mandatory.",
        StatusIncomplete:   "Waiting for customer",
        StatusReady:        "In Progress"
    );

    public static ProjectConfig RelaxedProjectConfig() => new(
        ProjectKey:         "HR",
        ProjectName:        "HR Requests",
        RequiredFields:     ["description"],
        CustomInstructions: "HR tickets only need a clear description.",
        StatusIncomplete:   "Waiting for customer",
        StatusReady:        "Open"
    );

    public static ProjectConfig ITProjectConfig() => new(
        ProjectKey:         "IT",
        ProjectName:        "IT Support",
        RequiredFields:     ["description", "environment", "steps_to_reproduce"],
        CustomInstructions: "Screenshots are optional for IT tickets.",
        StatusIncomplete:   "Waiting for customer",
        StatusReady:        "In Progress"
    );

    // ── JiraTicket builders ───────────────────────────────

    public static JiraTicket CompleteTicket() => new(
        Key:         "SD-1001",
        Summary:     "Login button not working on Chrome",
        Description: "When I click the login button on https://app.mycompany.com/login, nothing happens. " +
                     "Steps to reproduce: 1) Go to the login page 2) Enter credentials 3) Click Login. " +
                     "Environment: Production. Browser: Chrome 120. Expected: redirect to dashboard.",
        Status:      "Open",
        Assignee:    null,
        Reporter:    "John Smith",
        Project:     "SD",
        Attachments: [new JiraAttachment("att-1", "screenshot.png", "image/png", "https://jira/attachments/att-1")],
        Created:     DateTime.UtcNow.AddMinutes(-15)
    );

    public static JiraTicket TicketMissingAllInfo() => new(
        Key:         "SD-1002",
        Summary:     "Something is broken",
        Description: "",
        Status:      "Open",
        Assignee:    null,
        Reporter:    "Jane Doe",
        Project:     "SD",
        Attachments: [],
        Created:     DateTime.UtcNow.AddMinutes(-5)
    );

    public static JiraTicket TicketMissingScreenshot() => new(
        Key:         "SD-1003",
        Summary:     "Dashboard chart not loading",
        Description: "The sales chart on the dashboard at https://app.mycompany.com/dashboard doesn't load. " +
                     "Steps: 1) Login 2) Go to dashboard 3) Wait 10 seconds. Environment: Staging.",
        Status:      "Open",
        Assignee:    null,
        Reporter:    "Alice Johnson",
        Project:     "SD",
        Attachments: [],
        Created:     DateTime.UtcNow.AddMinutes(-20)
    );

    public static JiraTicket TicketMissingUrl() => new(
        Key:         "SD-1004",
        Summary:     "Button color is wrong",
        Description: "The submit button is showing in red instead of green. Steps: 1) Open the form 2) See the button. " +
                     "Environment: Production.",
        Status:      "Open",
        Assignee:    null,
        Reporter:    "Bob Williams",
        Project:     "SD",
        Attachments: [new JiraAttachment("att-2", "error.png", "image/png", "https://jira/attachments/att-2")],
        Created:     DateTime.UtcNow.AddMinutes(-30)
    );

    public static JiraTicket TicketAlreadyAssigned() => new(
        Key:         "SD-1005",
        Summary:     "Already assigned ticket",
        Description: "This ticket is already being worked on.",
        Status:      "In Progress",
        Assignee:    "dev@company.com",
        Reporter:    "User",
        Project:     "SD",
        Attachments: [],
        Created:     DateTime.UtcNow.AddHours(-2)
    );

    public static JiraTicket HRTicketWithDescription() => new(
        Key:         "HR-201",
        Summary:     "Request vacation days for December",
        Description: "I would like to request 5 vacation days from December 23 to December 27, 2024.",
        Status:      "Open",
        Assignee:    null,
        Reporter:    "Maria Garcia",
        Project:     "HR",
        Attachments: [],
        Created:     DateTime.UtcNow.AddMinutes(-10)
    );

    // ── ValidationResult builders ─────────────────────────

    public static ValidationResult CompleteResult() => new(
        IsComplete:         true,
        MissingFields:      [],
        PresentFields:      ["description", "screenshot", "url", "steps_to_reproduce", "environment"],
        Summary:            "Ticket has all required information.",
        CommentForReporter: "✅ Thank you! Your ticket has all the information our team needs. We'll start working on it shortly.",
        ConfidenceScore:    95
    );

    public static ValidationResult IncompleteResult(List<string>? missing = null) => new(
        IsComplete:         false,
        MissingFields:      missing ?? ["screenshot", "url"],
        PresentFields:      ["description", "steps_to_reproduce", "environment"],
        Summary:            "Ticket is missing required information.",
        CommentForReporter: "⚠️ Hi! To process your ticket we need: a screenshot and the URL where the issue occurs.",
        ConfidenceScore:    85
    );
}
