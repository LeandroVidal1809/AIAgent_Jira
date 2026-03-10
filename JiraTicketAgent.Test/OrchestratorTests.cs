using FluentAssertions;
using JiraTicketAgent.Worker.Agent;
using JiraTicketAgent.Worker.Config;
using JiraTicketAgent.Worker.Jira;
using JiraTicketAgent.Worker.Models;
using JiraTicketAgent.Worker.Skills;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace JiraTicketAgent.Tests;

/// <summary>
/// Tests of the complete Orchestrator flow.
// Verify that the skills are called in the correct order
/// and that the final result is consistent.
// </summary>
public class OrchestratorTests
{
    private readonly Mock<ILLMClient> _llmMock;
    private readonly Mock<IJiraClient> _jiraClientMock;
    private readonly TicketAgentOrchestrator _orchestrator;

    public OrchestratorTests()
    {
        _llmMock = new Mock<ILLMClient>();
        _jiraClientMock = new Mock<IJiraClient>();

        var config = BuildConfig();

        var validationSkill = new ValidationSkill(_llmMock.Object, Mock.Of<ILogger<ValidationSkill>>());
        var commentSkill = new JiraCommentSkill(_jiraClientMock.Object, Mock.Of<ILogger<JiraCommentSkill>>());
        var statusSkill = new JiraStatusSkill(_jiraClientMock.Object, Mock.Of<ILogger<JiraStatusSkill>>());
        var configLoader = new ProjectConfigLoader(config);

        _orchestrator = new TicketAgentOrchestrator(
            validationSkill, commentSkill, statusSkill, configLoader,
            Mock.Of<ILogger<TicketAgentOrchestrator>>()
        );
    }

    // ── Full flow: full ticket ───────────────────

    [Fact]
    public async Task Process_CompleteTicket_AllSkillsExecuteInOrder()
    {
        var ticket = TestHelpers.CompleteTicket();
        var callOrder = new List<string>();

        SetupLlmValidResponse(isComplete: true);

        _jiraClientMock
            .Setup(x => x.AddCommentAsync(ticket.Key, It.IsAny<string>()))
            .Callback<string, string>((_, _) => callOrder.Add("comment"))
            .ReturnsAsync(true);

        _jiraClientMock
            .Setup(x => x.TransitionTicketAsync(ticket.Key, "In Progress"))
            .Callback<string, string>((_, _) => callOrder.Add("status"))
            .ReturnsAsync(true);

        var result = await _orchestrator.ProcessAsync(ticket);

        result.Processed.Should().BeTrue();
        result.Validation!.IsComplete.Should().BeTrue();
        callOrder.Should().ContainInOrder("comment", "status");
    }

    [Fact]
    public async Task Process_CompleteTicket_ReturnsSuccessResult()
    {
        var ticket = TestHelpers.CompleteTicket();
        SetupLlmValidResponse(isComplete: true);
        SetupJiraSuccess(ticket.Key);

        var result = await _orchestrator.ProcessAsync(ticket);

        result.TicketKey.Should().Be(ticket.Key);
        result.Processed.Should().BeTrue();
        result.Error.Should().BeNull();
        result.Validation.Should().NotBeNull();
    }

    //Full flow: incomplete ticket

    [Fact]
    public async Task Process_IncompleteTicket_TransitionsToWaitingStatus()
    {
        var ticket = TestHelpers.TicketMissingAllInfo();
        SetupLlmValidResponse(isComplete: false);

        _jiraClientMock.Setup(x => x.AddCommentAsync(It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync(true);
        _jiraClientMock.Setup(x => x.TransitionTicketAsync(ticket.Key, "Waiting for customer")).ReturnsAsync(true);

        var result = await _orchestrator.ProcessAsync(ticket);

        result.Processed.Should().BeTrue();
        result.Validation!.IsComplete.Should().BeFalse();
        _jiraClientMock.Verify(x => x.TransitionTicketAsync(ticket.Key, "Waiting for customer"), Times.Once);
    }

    [Fact]
    public async Task Process_LlmFails_StillReturnsResult_DoesNotCrash()
    {
        var ticket = TestHelpers.CompleteTicket();

        _llmMock.Setup(x => x.SendAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>()))
                .ThrowsAsync(new Exception("LLM unavailable"));

        // El comment y status se llaman con el fallback result
        _jiraClientMock.Setup(x => x.AddCommentAsync(It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync(true);
        _jiraClientMock.Setup(x => x.TransitionTicketAsync(It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync(true);

        var result = await _orchestrator.ProcessAsync(ticket);

        // No debe explotar
        result.Should().NotBeNull();
        result.TicketKey.Should().Be(ticket.Key);
    }

    [Fact]
    public async Task ProcessBatch_MultipleTickets_ProcessesAll()
    {
        var tickets = new List<JiraTicket>
        {
            TestHelpers.CompleteTicket(),
            TestHelpers.TicketMissingScreenshot(),
            TestHelpers.HRTicketWithDescription()
        };

        SetupLlmValidResponse(isComplete: true);
        _jiraClientMock.Setup(x => x.AddCommentAsync(It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync(true);
        _jiraClientMock.Setup(x => x.TransitionTicketAsync(It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync(true);

        var results = await _orchestrator.ProcessBatchAsync(tickets);

        results.Should().HaveCount(3);
        results.Should().AllSatisfy(r => r.TicketKey.Should().NotBeNullOrEmpty());
    }

    [Fact]
    public async Task ProcessBatch_OneTicketFails_OthersContinue()
    {
        var tickets = new List<JiraTicket>
        {
            TestHelpers.CompleteTicket(),
            TestHelpers.TicketMissingAllInfo()
        };

        // First call fails, second succeeds
        _llmMock.SetupSequence(x => x.SendAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>()))
                .ThrowsAsync(new Exception("First call failed"))
                .ReturnsAsync(ValidLlmJson(isComplete: false));

        _jiraClientMock.Setup(x => x.AddCommentAsync(It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync(true);
        _jiraClientMock.Setup(x => x.TransitionTicketAsync(It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync(true);

        var results = await _orchestrator.ProcessBatchAsync(tickets);

        // Both must have a result (the first with an error, the second processed)
        results.Should().HaveCount(2);
    }

    // ── Helpers ───────────────────────────────────────────

    private void SetupLlmValidResponse(bool isComplete)
    {
        _llmMock.Setup(x => x.SendAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>()))
                .ReturnsAsync(ValidLlmJson(isComplete));
    }

    private void SetupJiraSuccess(string ticketKey)
    {
        _jiraClientMock.Setup(x => x.AddCommentAsync(ticketKey, It.IsAny<string>())).ReturnsAsync(true);
        _jiraClientMock.Setup(x => x.TransitionTicketAsync(ticketKey, It.IsAny<string>())).ReturnsAsync(true);
    }

    private string ValidLlmJson(bool isComplete) => isComplete
        ? """
          {
            "isComplete": true,
            "presentFields": ["description","screenshot","url","steps_to_reproduce","environment"],
            "missingFields": [],
            "summary": "Ticket is complete.",
            "confidenceScore": 92,
            "commentForReporter": "Your ticket has all required info. We will start working on it."
          }
          """
        : """
          {
            "isComplete": false,
            "presentFields": ["description"],
            "missingFields": ["screenshot","url","steps_to_reproduce","environment"],
            "summary": "Ticket is missing information.",
            "confidenceScore": 88,
            "commentForReporter": "Hi! We need more information to process your ticket."
          }
          """;

    private IConfiguration BuildConfig()
    {
        var data = new Dictionary<string, string?>
        {
            ["Projects:0:ProjectKey"] = "SD",
            ["Projects:0:ProjectName"] = "Service Desk",
            ["Projects:0:RequiredFields:0"] = "description",
            ["Projects:0:RequiredFields:1"] = "screenshot",
            ["Projects:0:RequiredFields:2"] = "url",
            ["Projects:0:RequiredFields:3"] = "steps_to_reproduce",
            ["Projects:0:RequiredFields:4"] = "environment",
            ["Projects:0:CustomInstructions"] = "Be strict.",
            ["Projects:0:StatusIncomplete"] = "Waiting for customer",
            ["Projects:0:StatusReady"] = "In Progress",
            ["Projects:1:ProjectKey"] = "HR",
            ["Projects:1:ProjectName"] = "HR Requests",
            ["Projects:1:RequiredFields:0"] = "description",
            ["Projects:1:CustomInstructions"] = "Only description needed.",
            ["Projects:1:StatusIncomplete"] = "Waiting for customer",
            ["Projects:1:StatusReady"] = "Open",
        };
        return new ConfigurationBuilder()
            .AddInMemoryCollection(data)
            .Build();
    }
}