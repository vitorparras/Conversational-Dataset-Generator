namespace Core.Persistence.Custody;

/// <summary>How an attempt that met another writer is made again: the attempts in all, the first included, and the wait before each one after the first.</summary>
/// <param name="Attempts">The attempts in all, the first included; at least one.</param>
/// <param name="Wait">The wait before an attempt after the first, which follows the cancellation it is given.</param>
public sealed record RetryPlan(int Attempts, Func<CancellationToken, Task> Wait)
{
    /// <summary>The plan of the attempts given with the same wait before each one after the first.</summary>
    /// <param name="attempts">The attempts in all, the first included; at least one.</param>
    /// <param name="wait">The time waited before an attempt after the first.</param>
    public static RetryPlan Fixed(int attempts, TimeSpan wait) => new(attempts, cancellationToken => Task.Delay(wait, cancellationToken));
}
