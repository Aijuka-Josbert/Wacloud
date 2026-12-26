using Wacloud.Core.Enums;

namespace Wacloud.Services;

public class SlaCalculator
{
    public (DateTime ResponseDueAtUtc, DateTime ResolutionDueAtUtc)
        Calculate(TicketPriority priority, DateTime createdAtUtc)
    {
        var (responseHours, resolutionHours) = priority switch
        {
            TicketPriority.Critical => (1, 4),
            TicketPriority.High => (4, 8),
            TicketPriority.Medium => (8, 24),
            TicketPriority.Low => (24, 72),
            _ => throw new ArgumentOutOfRangeException(
                nameof(priority),
                priority,
                "Unsupported ticket priority.")
        };

        return (
            createdAtUtc.AddHours(responseHours),
            createdAtUtc.AddHours(resolutionHours)
        );
    }

    public bool IsApproachingSla(
        DateTime createdAtUtc,
        DateTime dueAtUtc,
        DateTime nowUtc,
        double thresholdRatio = 0.75)
    {
        if (nowUtc >= dueAtUtc)
            return false;

        var totalWindow = dueAtUtc - createdAtUtc;
        if (totalWindow <= TimeSpan.Zero)
            return false;

        var elapsed = nowUtc - createdAtUtc;
        return elapsed.TotalSeconds / totalWindow.TotalSeconds >= thresholdRatio;
    }
}
