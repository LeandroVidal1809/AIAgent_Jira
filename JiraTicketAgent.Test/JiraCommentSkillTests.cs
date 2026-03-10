using FluentAssertions;
using JiraTicketAgent.Worker.Jira;
using JiraTicketAgent.Worker.Skills;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace JiraTicketAgent.Tests;

public class JiraCommentSkillTests
{
    private readonly Mock<IJiraClient> _jiraClientMock;
    private readonly Mock<ILogger<JiraCommentSkill>> _loggerMock;
    private readonly JiraCommentSkill _skill;

    public JiraCommentSkillTests()
    {
        _jiraClientMock = new Mock<IJiraClient>();
        _loggerMock = new Mock<ILogger<JiraCommentSkill>>();
        _skill = new JiraCommentSkill(_jiraClientMock.Object, _loggerMock.Object);
    }

    [Fact]
    public async Task Execute_SuccessfulPost_ReturnsTrue()
    {
        var ticket = TestHelpers.CompleteTicket();
        var result = TestHelpers.CompleteResult();
        var config = TestHelpers.StrictProjectConfig();

        _jiraClientMock
            .Setup(x => x.AddCommentAsync(ticket.Key, It.IsAny<string>()))
            .ReturnsAsync(true);

        var success = await _skill.ExecuteAsync(ticket, result, config);

        success.Should().BeTrue();
        _jiraClientMock.Verify(x => x.AddCommentAsync(ticket.Key, It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task Execute_JiraApiFails_ReturnsFalse()
    {
        var ticket = TestHelpers.CompleteTicket();
        var result = TestHelpers.CompleteResult();
        var config = TestHelpers.StrictProjectConfig();

        _jiraClientMock
            .Setup(x => x.AddCommentAsync(It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(false);

        var success = await _skill.ExecuteAsync(ticket, result, config);

        success.Should().BeFalse();
    }

    [Fact]
    public async Task Execute_CompleteTicket_CommentContainsSuccessIndicator()
    {
        var ticket = TestHelpers.CompleteTicket();
        var result = TestHelpers.CompleteResult();
        var config = TestHelpers.StrictProjectConfig();
        string? capturedComment = null;

        _jiraClientMock
            .Setup(x => x.AddCommentAsync(ticket.Key, It.IsAny<string>()))
            .Callback<string, string>((_, comment) => capturedComment = comment)
            .ReturnsAsync(true);

        await _skill.ExecuteAsync(ticket, result, config);

        capturedComment.Should().NotBeNull();
        capturedComment.Should().Contain("✅");
        capturedComment.Should().Contain("Ticket Agent");
    }

    [Fact]
    public async Task Execute_IncompleteTicket_CommentContainsWarningIndicator()
    {
        var ticket = TestHelpers.TicketMissingAllInfo();
        var result = TestHelpers.IncompleteResult();
        var config = TestHelpers.StrictProjectConfig();
        string? capturedComment = null;

        _jiraClientMock
            .Setup(x => x.AddCommentAsync(ticket.Key, It.IsAny<string>()))
            .Callback<string, string>((_, comment) => capturedComment = comment)
            .ReturnsAsync(true);

        await _skill.ExecuteAsync(ticket, result, config);

        capturedComment.Should().Contain("⚠️");
        capturedComment.Should().Contain("Ticket Agent");
    }

    [Fact]
    public async Task Execute_Always_CommentIncludesReporterMessage()
    {
        var ticket = TestHelpers.CompleteTicket();
        var result = TestHelpers.CompleteResult();
        var config = TestHelpers.StrictProjectConfig();
        string? capturedComment = null;

        _jiraClientMock
            .Setup(x => x.AddCommentAsync(ticket.Key, It.IsAny<string>()))
            .Callback<string, string>((_, comment) => capturedComment = comment)
            .ReturnsAsync(true);

        await _skill.ExecuteAsync(ticket, result, config);

        // El comentario debe incluir el mensaje redactado por el LLM
        capturedComment.Should().Contain(result.CommentForReporter);
    }

    [Fact]
    public async Task Execute_Always_CommentIncludesConfidenceScore()
    {
        var ticket = TestHelpers.CompleteTicket();
        var result = TestHelpers.CompleteResult();
        var config = TestHelpers.StrictProjectConfig();
        string? capturedComment = null;

        _jiraClientMock
            .Setup(x => x.AddCommentAsync(ticket.Key, It.IsAny<string>()))
            .Callback<string, string>((_, comment) => capturedComment = comment)
            .ReturnsAsync(true);

        await _skill.ExecuteAsync(ticket, result, config);

        capturedComment.Should().Contain("Confidence");
        capturedComment.Should().Contain("%");
    }

    [Fact]
    public async Task Execute_JiraThrowsException_PropagatesException()
    {
        var ticket = TestHelpers.CompleteTicket();
        var result = TestHelpers.CompleteResult();
        var config = TestHelpers.StrictProjectConfig();

        _jiraClientMock
            .Setup(x => x.AddCommentAsync(It.IsAny<string>(), It.IsAny<string>()))
            .ThrowsAsync(new HttpRequestException("Connection refused"));

        var act = () => _skill.ExecuteAsync(ticket, result, config);

        await act.Should().ThrowAsync<HttpRequestException>();
    }
}