using FluentAssertions;
using JiraTicketAgent.Worker.Agent;
using JiraTicketAgent.Worker.Skills;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace JiraTicketAgent.Tests;

/// <summary>
/// ValidationSkill Tests.
//  We mock ILLMClient to control exactly what the LLM returns
/// and test all code paths without spending real tokens.
// </summary>
public class ValidationSkillTests
{
    private readonly Mock<ILLMClient> _llmMock;
    private readonly Mock<ILogger<ValidationSkill>> _loggerMock;
    private readonly ValidationSkill _skill;

    public ValidationSkillTests()
    {
        _llmMock    = new Mock<ILLMClient>();
        _loggerMock = new Mock<ILogger<ValidationSkill>>();
        _skill      = new ValidationSkill(_llmMock.Object, _loggerMock.Object);
    }

    // ── Cases: complete ticket ────────────────────────────

    [Fact]
    public async Task Execute_CompleteTicket_ReturnsIsCompleteTrue()
    {
        // Arrange
        var ticket = TestHelpers.CompleteTicket();
        var config = TestHelpers.StrictProjectConfig();
        SetupLlmResponse("""
            {
              "isComplete": true,
              "presentFields": ["description", "screenshot", "url", "steps_to_reproduce", "environment"],
              "missingFields": [],
              "summary": "Ticket has all required information.",
              "confidenceScore": 95,
              "commentForReporter": "Thank you! Your ticket is complete and ready for our team."
            }
            """);

        // Act
        var result = await _skill.ExecuteAsync(ticket, config);

        // Assert
        result.IsComplete.Should().BeTrue();
        result.MissingFields.Should().BeEmpty();
        result.PresentFields.Should().HaveCount(5);
        result.ConfidenceScore.Should().BeGreaterThan(80);
    }

    [Fact]
    public async Task Execute_CompleteTicket_CommentShouldBePositive()
    {
        var ticket = TestHelpers.CompleteTicket();
        var config = TestHelpers.StrictProjectConfig();
        SetupLlmResponse("""
            {
              "isComplete": true,
              "presentFields": ["description", "screenshot", "url", "steps_to_reproduce", "environment"],
              "missingFields": [],
              "summary": "All good.",
              "confidenceScore": 90,
              "commentForReporter": "✅ Your ticket is complete, we will start working on it."
            }
            """);

        var result = await _skill.ExecuteAsync(ticket, config);

        result.CommentForReporter.Should().NotBeNullOrEmpty();
        result.IsComplete.Should().BeTrue();
    }

    // ── Cases: INCOMPLETE ticket ──────────────────────────

    [Fact]
    public async Task Execute_TicketMissingAllInfo_ReturnsIsCompleteFalse()
    {
        var ticket = TestHelpers.TicketMissingAllInfo();
        var config = TestHelpers.StrictProjectConfig();
        SetupLlmResponse("""
            {
              "isComplete": false,
              "presentFields": [],
              "missingFields": ["description", "screenshot", "url", "steps_to_reproduce", "environment"],
              "summary": "Ticket is missing all required information.",
              "confidenceScore": 99,
              "commentForReporter": "Hi! To process your ticket, we need: a description, screenshot, URL, steps to reproduce, and environment."
            }
            """);

        var result = await _skill.ExecuteAsync(ticket, config);

        result.IsComplete.Should().BeFalse();
        result.MissingFields.Should().HaveCount(5);
        result.PresentFields.Should().BeEmpty();
    }

    [Fact]
    public async Task Execute_TicketMissingScreenshot_IdentifiesCorrectMissingField()
    {
        var ticket = TestHelpers.TicketMissingScreenshot();
        var config = TestHelpers.StrictProjectConfig();
        SetupLlmResponse("""
            {
              "isComplete": false,
              "presentFields": ["description", "url", "steps_to_reproduce", "environment"],
              "missingFields": ["screenshot"],
              "summary": "Missing screenshot.",
              "confidenceScore": 92,
              "commentForReporter": "Hi! Could you please attach a screenshot showing the issue?"
            }
            """);

        var result = await _skill.ExecuteAsync(ticket, config);

        result.IsComplete.Should().BeFalse();
        result.MissingFields.Should().ContainSingle().Which.Should().Be("screenshot");
        result.PresentFields.Should().Contain("url");
        result.PresentFields.Should().Contain("description");
    }

    [Fact]
    public async Task Execute_TicketMissingUrl_IdentifiesUrlAsMissing()
    {
        var ticket = TestHelpers.TicketMissingUrl();
        var config = TestHelpers.StrictProjectConfig();
        SetupLlmResponse("""
            {
              "isComplete": false,
              "presentFields": ["description", "screenshot", "steps_to_reproduce", "environment"],
              "missingFields": ["url"],
              "summary": "Missing the URL where the issue occurs.",
              "confidenceScore": 88,
              "commentForReporter": "Hi! Could you share the URL where this issue occurs?"
            }
            """);

        var result = await _skill.ExecuteAsync(ticket, config);

        result.IsComplete.Should().BeFalse();
        result.MissingFields.Should().Contain("url");
        result.PresentFields.Should().Contain("screenshot");
    }

    // ── Cases: configuration by project ─────────────────

    [Fact]
    public async Task Execute_HRTicketWithDescriptionOnly_IsCompleteForRelaxedConfig()
    {
        // An HR ticket only needs a description
        var ticket = TestHelpers.HRTicketWithDescription();
        var config = TestHelpers.RelaxedProjectConfig();
        SetupLlmResponse("""
            {
              "isComplete": true,
              "presentFields": ["description"],
              "missingFields": [],
              "summary": "HR ticket has required description.",
              "confidenceScore": 97,
              "commentForReporter": "Thank you! Your request has been received and will be processed."
            }
            """);

        var result = await _skill.ExecuteAsync(ticket, config);

        // For HR, only description is required → must be complete
        result.IsComplete.Should().BeTrue();
        result.MissingFields.Should().BeEmpty();
    }

    [Fact]
    public async Task Execute_SameTicket_DifferentProjectConfig_DifferentResult()
    {
        // The same incomplete ticket may be valid for HR but not for SD
        var ticket = TestHelpers.HRTicketWithDescription();

        // For SD (strict): incomplete (missing screenshot, URL, etc.)
        var sdConfig = TestHelpers.StrictProjectConfig();
        SetupLlmResponse("""
            {
              "isComplete": false,
              "presentFields": ["description"],
              "missingFields": ["screenshot", "url", "steps_to_reproduce", "environment"],
              "summary": "Missing required fields for SD.",
              "confidenceScore": 90,
              "commentForReporter": "We need more information to process this SD ticket."
            }
            """);
        var sdResult = await _skill.ExecuteAsync(ticket, sdConfig);

        SetupLlmResponse("""
            {
              "isComplete": true,
              "presentFields": ["description"],
              "missingFields": [],
              "summary": "HR ticket is complete.",
              "confidenceScore": 95,
              "commentForReporter": "Thank you! Your HR request has been received."
            }
            """);
        var hrResult = await _skill.ExecuteAsync(ticket, TestHelpers.RelaxedProjectConfig());

        sdResult.IsComplete.Should().BeFalse();
        hrResult.IsComplete.Should().BeTrue();
    }


    [Fact]
    public async Task Execute_LlmThrowsException_ReturnsFallbackResult()
    {
        var ticket = TestHelpers.CompleteTicket();
        var config = TestHelpers.StrictProjectConfig();

        _llmMock.Setup(x => x.SendAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>()))
                .ThrowsAsync(new Exception("Network error"));

        var result = await _skill.ExecuteAsync(ticket, config);

        result.Should().NotBeNull();
        result.IsComplete.Should().BeFalse();
        result.ConfidenceScore.Should().Be(0);
        result.MissingFields.Should().Contain("analysis_failed");
    }

    [Fact]
    public async Task Execute_LlmReturnsInvalidJson_ReturnsFallbackResult()
    {
        var ticket = TestHelpers.CompleteTicket();
        var config = TestHelpers.StrictProjectConfig();
        SetupLlmResponse("This is not valid JSON at all {broken");

        var result = await _skill.ExecuteAsync(ticket, config);

        result.Should().NotBeNull();
        result.IsComplete.Should().BeFalse();
        result.ConfidenceScore.Should().Be(0);
    }

    [Fact]
    public async Task Execute_LlmReturnsJsonWithMarkdown_ParsesCorrectly()
    {
        // The model sometimes returns JSON with backticks even though we asked it not to.
        var ticket = TestHelpers.CompleteTicket();
        var config = TestHelpers.StrictProjectConfig();
        SetupLlmResponse("""
            ```json
            {
              "isComplete": true,
              "presentFields": ["description", "screenshot"],
              "missingFields": [],
              "summary": "Complete.",
              "confidenceScore": 88,
              "commentForReporter": "All good!"
            }
            ```
            """);

        var result = await _skill.ExecuteAsync(ticket, config);

        result.IsComplete.Should().BeTrue();
    }

    [Fact]
    public async Task Execute_LlmReturnsEmptyResponse_ReturnsFallback()
    {
        var ticket = TestHelpers.CompleteTicket();
        var config = TestHelpers.StrictProjectConfig();
        SetupLlmResponse("");

        var result = await _skill.ExecuteAsync(ticket, config);

        result.IsComplete.Should().BeFalse();
        result.ConfidenceScore.Should().Be(0);
    }


    [Fact]
    public async Task Execute_Always_ReturnsNonEmptyComment()
    {
        var ticket = TestHelpers.CompleteTicket();
        var config = TestHelpers.StrictProjectConfig();
        SetupLlmResponse("""
            {
              "isComplete": true,
              "presentFields": ["description"],
              "missingFields": [],
              "summary": "OK",
              "confidenceScore": 80,
              "commentForReporter": "Ticket is ready."
            }
            """);

        var result = await _skill.ExecuteAsync(ticket, config);

        result.CommentForReporter.Should().NotBeNullOrWhiteSpace();
        result.Summary.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task Execute_Always_ConfidenceScoreInValidRange()
    {
        var ticket = TestHelpers.CompleteTicket();
        var config = TestHelpers.StrictProjectConfig();
        SetupLlmResponse("""
            {
              "isComplete": true,
              "presentFields": ["description"],
              "missingFields": [],
              "summary": "OK",
              "confidenceScore": 75,
              "commentForReporter": "Ready."
            }
            """);

        var result = await _skill.ExecuteAsync(ticket, config);

        result.ConfidenceScore.Should().BeInRange(0, 100);
    }

    // ── Helper ────────────────────────────────────────────

    private void SetupLlmResponse(string json)
    {
        _llmMock.Setup(x => x.SendAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>()))
                .ReturnsAsync(json);
    }
}
