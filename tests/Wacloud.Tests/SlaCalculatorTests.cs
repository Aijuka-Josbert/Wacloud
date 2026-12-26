using Wacloud.Core.Enums;
using Wacloud.Services;
using Xunit;

namespace Wacloud.Tests;

public class SlaCalculatorTests
{
    private readonly SlaCalculator _calculator = new();

    [Theory]
    [InlineData(TicketPriority.Critical, 1, 4)]
    [InlineData(TicketPriority.High, 4, 8)]
    [InlineData(TicketPriority.Medium, 8, 24)]
    [InlineData(TicketPriority.Low, 24, 72)]
    public void Calculate_ReturnsExpectedResponseAndResolutionDeadlines(
        TicketPriority priority,
        int expectedResponseHours,
        int expectedResolutionHours)
    {
        var created = new DateTime(2026, 12, 26, 10, 0, 0, DateTimeKind.Utc);

        var (responseDue, resolutionDue) = _calculator.Calculate(priority, created);

        Assert.Equal(created.AddHours(expectedResponseHours), responseDue);
        Assert.Equal(created.AddHours(expectedResolutionHours), resolutionDue);
    }

    [Fact]
    public void IsApproachingSla_ReturnsTrueWhenAtOrAbove75PercentElapsed()
    {
        var created = new DateTime(2026, 12, 26, 10, 0, 0, DateTimeKind.Utc);
        var due = created.AddHours(4);

        Assert.False(_calculator.IsApproachingSla(created, due, created.AddHours(2)));
        Assert.True(_calculator.IsApproachingSla(created, due, created.AddHours(3)));
        Assert.True(_calculator.IsApproachingSla(created, due, created.AddHours(3.5)));
        Assert.False(_calculator.IsApproachingSla(created, due, created.AddHours(4.5)));
    }
}
