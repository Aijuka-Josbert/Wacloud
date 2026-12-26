using Wacloud.Core.Enums;
using Wacloud.Services;
using Xunit;

namespace Wacloud.Tests;

public class TicketWorkflowValidatorTests
{
    private readonly TicketWorkflowValidator _validator = new();

    [Theory]
    [InlineData(TicketStatus.InProgress, TicketStatus.Pending, true)]
    [InlineData(TicketStatus.InProgress, TicketStatus.Escalated, true)]
    [InlineData(TicketStatus.InProgress, TicketStatus.Resolved, true)]
    [InlineData(TicketStatus.Escalated, TicketStatus.InProgress, true)]
    [InlineData(TicketStatus.Escalated, TicketStatus.Resolved, true)]
    [InlineData(TicketStatus.Pending, TicketStatus.Escalated, true)]
    [InlineData(TicketStatus.Closed, TicketStatus.InProgress, false)]
    [InlineData(TicketStatus.Open, TicketStatus.Closed, false)]
    [InlineData(TicketStatus.Resolved, TicketStatus.InProgress, false)]
    [InlineData(TicketStatus.InProgress, TicketStatus.Closed, false)]
    [InlineData(TicketStatus.InProgress, TicketStatus.InProgress, false)]
    public void CanAgentTransition_EnforcesStrictWorkflowRules(
        TicketStatus current,
        TicketStatus target,
        bool expected)
    {
        var result = _validator.CanAgentTransition(current, target);
        Assert.Equal(expected, result);
    }

    [Fact]
    public void AdminCloseAndReopen_OnlyPermitValidStates()
    {
        Assert.True(_validator.CanAdminClose(TicketStatus.Resolved));
        Assert.False(_validator.CanAdminClose(TicketStatus.Open));
        Assert.False(_validator.CanAdminClose(TicketStatus.InProgress));

        Assert.True(_validator.CanAdminReopen(TicketStatus.Closed));
        Assert.False(_validator.CanAdminReopen(TicketStatus.Resolved));
        Assert.False(_validator.CanAdminReopen(TicketStatus.Open));
    }
}
