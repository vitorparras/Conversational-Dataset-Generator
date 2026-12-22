using System.Security.Cryptography;

namespace Core.Persistence.Custody;

/// <summary>How an attempt that met another writer is made again: the attempts in all, the first included, and the wait before each one after the first.</summary>
/// <param name="Attempts">The attempts in all, the first included; at least one.</param>
/// <param name="Wait">The wait before an attempt after the first, which follows the cancellation it is given.</param>
public sealed record RetryPlan(int Attempts, Func<CancellationToken, Task> Wait)
{
    /// <summary>
    /// The attempts in all of whoever writes to the chain. An attempt is lost only to a writing that took the link, so as many people as the attempts, each with one writing at the same moment, are all recorded.
    /// </summary>
    internal const int ChainAttempts = 10;

    private const int ShortestChainWait = 10;
    private const int LongestChainWait = 250;

    /// <summary>
    /// The plan of whoever writes to the chain, which gives each link to one writer: <see cref="ChainAttempts" /> attempts unless others are given, with a short random wait before each one after the
    /// first, so that the writers that met do not meet again at once.
    /// </summary>
    /// <param name="time">The clock the wait runs on; the one of the system when none is given.</param>
    /// <param name="attempts">The attempts in all, the first included; at least one.</param>
    public static RetryPlan OfTheChain(TimeProvider? time = null, int attempts = ChainAttempts) => new(
        attempts,
        cancellationToken => Task.Delay(
            TimeSpan.FromMilliseconds(RandomNumberGenerator.GetInt32(ShortestChainWait, LongestChainWait + 1)), time ?? TimeProvider.System, cancellationToken));

    /// <summary>The plan of the attempts given with the same wait before each one after the first.</summary>
    /// <param name="attempts">The attempts in all, the first included; at least one.</param>
    /// <param name="wait">The time waited before an attempt after the first.</param>
    public static RetryPlan Fixed(int attempts, TimeSpan wait) => new(attempts, cancellationToken => Task.Delay(wait, cancellationToken));
}
