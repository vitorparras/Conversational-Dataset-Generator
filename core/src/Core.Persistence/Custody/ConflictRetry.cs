namespace Core.Persistence.Custody;

/// <summary>
/// The one repeating of an attempt that met another writer, at the same link of the chain or in the serializing of the database: the attempt is made again, after the wait of the plan,
/// while its answer is a conflict and the plan has attempts left. Any other answer is the answer of the first attempt that gave it; after the last attempt, its answer comes back.
/// </summary>
public static class ConflictRetry
{
    /// <summary>Makes the attempt, and again after the wait while it conflicts and there are attempts left; the last answer is the one that comes back.</summary>
    /// <typeparam name="T">The answer of the attempt.</typeparam>
    /// <param name="attempt">The attempt, which opens its own transaction each time it runs.</param>
    /// <param name="conflicted">Whether the answer is a conflict with another writer.</param>
    /// <param name="plan">The attempts in all and the wait between two.</param>
    /// <param name="cancellationToken">Cancels the wait between two attempts.</param>
    public static Task<T> RunAsync<T>(Func<Task<T>> attempt, Func<T, bool> conflicted, RetryPlan plan, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(attempt);
        ArgumentNullException.ThrowIfNull(conflicted);
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(plan.Attempts);
        return RepeatedAsync(attempt, conflicted, plan, cancellationToken);
    }

    private static async Task<T> RepeatedAsync<T>(Func<Task<T>> attempt, Func<T, bool> conflicted, RetryPlan plan, CancellationToken cancellationToken)
    {
        var result = await attempt().ConfigureAwait(false);
        for (var made = 1; made < plan.Attempts && conflicted(result); made++)
        {
            await plan.Wait(cancellationToken).ConfigureAwait(false);
            result = await attempt().ConfigureAwait(false);
        }

        return result;
    }
}
