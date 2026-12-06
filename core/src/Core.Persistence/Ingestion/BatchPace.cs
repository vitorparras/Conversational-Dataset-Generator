using System.Security.Cryptography;
using Core.Persistence.Custody;

namespace Core.Persistence.Ingestion;

/// <summary>
/// How a write to a batch that met another writer at the same link of the chain is made again (see <see cref="ConflictRetry" />): at most <see cref="Attempts" /> attempts in all, with a
/// short random wait between them, so that two writers that met do not meet again at once.
/// </summary>
internal static class BatchPace
{
    /// <summary>The attempts in all, the first included.</summary>
    internal const int Attempts = 3;

    private const int ShortestWait = 10;
    private const int LongestWait = 250;

    /// <summary>The plan of <see cref="Attempts" /> attempts.</summary>
    internal static RetryPlan Plan { get; } = Over(Attempts);

    /// <summary>Makes the review of a batch again while it collides, up to <see cref="Attempts" /> attempts in all.</summary>
    internal static Task<BatchReviewResult> RetriedAsync(Func<Task<BatchReviewResult>> attempt, CancellationToken cancellationToken) =>
        ConflictRetry.RunAsync(attempt, result => result.Collided, Plan, cancellationToken);

    /// <summary>The plan of the attempts given, with the random wait.</summary>
    internal static RetryPlan Over(int attempts) =>
        new(attempts, cancellationToken => Task.Delay(RandomNumberGenerator.GetInt32(ShortestWait, LongestWait), cancellationToken));
}
