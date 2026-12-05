namespace Core.Persistence.Custody;

/// <summary>How an attempt that met another writer is made again: the attempts in all, the first included, and the wait before each one after the first.</summary>
/// <param name="Attempts">The attempts in all, the first included; at least one.</param>
/// <param name="Wait">The wait before an attempt after the first, which follows the cancellation it is given.</param>
public sealed record RetryPlan(int Attempts, Func<CancellationToken, Task> Wait);
