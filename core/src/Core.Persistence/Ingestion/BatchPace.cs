using Core.Persistence.Custody;

namespace Core.Persistence.Ingestion;

/// <summary>How the review of a batch that met another writer at the same link of the chain is made again (see <see cref="RetryPlan.OfTheChain" />).</summary>
internal static class BatchPace
{
    /// <summary>Makes the review of a batch again while it collides.</summary>
    internal static Task<BatchReviewResult> RetriedAsync(Func<Task<BatchReviewResult>> attempt, CancellationToken cancellationToken) =>
        ConflictRetry.RunAsync(attempt, result => result.Collided, RetryPlan.OfTheChain(), cancellationToken);
}
