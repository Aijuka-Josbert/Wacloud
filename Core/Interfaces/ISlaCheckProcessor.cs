namespace Wacloud.Core.Interfaces;

public sealed record SlaCheckSummary(
    int EvaluatedCount,
    int NewBreachesCount,
    int ApproachingCount);

public interface ISlaCheckProcessor
{
    Task<SlaCheckSummary> CheckSlaAsync(
        CancellationToken cancellationToken = default);
}
