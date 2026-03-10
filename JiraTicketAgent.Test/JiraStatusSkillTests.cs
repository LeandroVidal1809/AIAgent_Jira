using FluentAssertions;
using JiraTicketAgent.Worker.Jira;
using JiraTicketAgent.Worker.Skills;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace JiraTicketAgent.Tests;

public class JiraStatusSkillTests
{
    private readonly Mock<IJiraClient> _jiraClientMock;
    private readonly Mock<ILogger<JiraStatusSkill>> _loggerMock;
    private readonly JiraStatusSkill _skill;

    public JiraStatusSkillTests()
    {
        _jiraClientMock = new Mock<IJiraClient>();
        _loggerMock = new Mock<ILogger<JiraStatusSkill>>();
        _skill = new JiraStatusSkill(_jiraClientMock.Object, _loggerMock.Object);
    }

    [Fact]
    public async Task Execute_CompleteTicket_TransitionsToReadyStatus()
    {
        var ticket = TestHelpers.CompleteTicket();
        var result = TestHelpers.CompleteResult();
        var config = TestHelpers.StrictProjectConfig(); // StatusReady = "In Progress"

        _jiraClientMock
            .Setup(x => x.TransitionTicketAsync(ticket.Key, "In Progress"))
            .ReturnsAsync(true);

        var success = await _skill.ExecuteAsync(ticket, result, config);

        success.Should().BeTrue();
        _jiraClientMock.Verify(x => x.TransitionTicketAsync(ticket.Key, "In Progress"), Times.Once);
        _jiraClientMock.Verify(x => x.TransitionTicketAsync(ticket.Key, "Waiting for customer"), Times.Never);
    }

    [Fact]
    public async Task Execute_IncompleteTicket_TransitionsToIncompleteStatus()
    {
        var ticket = TestHelpers.TicketMissingAllInfo();
        var result = TestHelpers.IncompleteResult();
        var config = TestHelpers.StrictProjectConfig(); // StatusIncomplete = "Waiting for customer"

        _jiraClientMock
            .Setup(x => x.TransitionTicketAsync(ticket.Key, "Waiting for customer"))
            .ReturnsAsync(true);

        var success = await _skill.ExecuteAsync(ticket, result, config);

        success.Should().BeTrue();
        _jiraClientMock.Verify(x => x.TransitionTicketAsync(ticket.Key, "Waiting for customer"), Times.Once);
    }

    [Fact]
    public async Task Execute_TicketAlreadyInTargetStatus_SkipsTransition()
    {
        // Ticket is already in "Waiting for customer" and the result is incomplete
        var ticket = TestHelpers.TicketMissingAllInfo() with { Status = "Waiting for customer" };
        var result = TestHelpers.IncompleteResult();
        var config = TestHelpers.StrictProjectConfig();

        var success = await _skill.ExecuteAsync(ticket, result, config);

        // You should not call Jira if it is already in the correct state
        success.Should().BeTrue();
        _jiraClientMock.Verify(x => x.TransitionTicketAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Execute_DifferentProjectConfigs_UsesCorrectStatusNames()
    {
        var result = TestHelpers.CompleteResult();

        // SD project: StatusReady = "In Progress"
        var sdTicket = TestHelpers.CompleteTicket();
        var sdConfig = TestHelpers.StrictProjectConfig();
        _jiraClientMock.Setup(x => x.TransitionTicketAsync(sdTicket.Key, "In Progress")).ReturnsAsync(true);
        await _skill.ExecuteAsync(sdTicket, result, sdConfig);
        _jiraClientMock.Verify(x => x.TransitionTicketAsync(sdTicket.Key, "In Progress"), Times.Once);

        // HR project: StatusReady = "Open"
        var hrTicket = TestHelpers.HRTicketWithDescription() with { Key = "HR-999" };
        var hrConfig = TestHelpers.RelaxedProjectConfig();
        _jiraClientMock.Setup(x => x.TransitionTicketAsync(hrTicket.Key, "Open")).ReturnsAsync(true);
        await _skill.ExecuteAsync(hrTicket, result, hrConfig);
        _jiraClientMock.Verify(x => x.TransitionTicketAsync(hrTicket.Key, "Open"), Times.Once);
    }

    [Fact]
    public async Task Execute_TransitionNotFound_ReturnsFalse()
    {
        var ticket = TestHelpers.CompleteTicket();
        var result = TestHelpers.CompleteResult();
        var config = TestHelpers.StrictProjectConfig();

        // Jira returns false: the transition does not exist in the project workflow
        _jiraClientMock
            .Setup(x => x.TransitionTicketAsync(It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(false);

        var success = await _skill.ExecuteAsync(ticket, result, config);

        success.Should().BeFalse();
    }

    [Fact]
    public async Task Execute_StatusComparison_IsCaseInsensitive()
    {
        // The ticket status comes in a different casing than the config
        var ticket = TestHelpers.TicketMissingAllInfo() with { Status = "WAITING FOR CUSTOMER" };
        var result = TestHelpers.IncompleteResult();
        var config = TestHelpers.StrictProjectConfig(); // StatusIncomplete = "Waiting for customer"

        var success = await _skill.ExecuteAsync(ticket, result, config);

        // You shouldn't transition because you're already in that state (case insensitive)
        success.Should().BeTrue();
        _jiraClientMock.Verify(x => x.TransitionTicketAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }
}