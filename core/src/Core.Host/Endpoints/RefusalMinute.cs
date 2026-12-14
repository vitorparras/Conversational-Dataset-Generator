namespace Core.Host.Endpoints;

/// <summary>
/// Admits to the chain at most one refusal of a person, a route and a reason each minute; the others go only to the log. A minute counts only a refusal the chain took: one of the
/// three that comes while the chain writes waits for it, and goes in its place if the chain did not take it.
/// </summary>
internal sealed class RefusalMinute
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    // shortcut: an entry is never dropped; it grows to people × routes × reasons at most, so drop the old ones if that ever counts.
    private readonly Dictionary<(long Subject, string Route, AccessRefusal Reason), Hold> held = [];
    private readonly Lock gate = new();

    /// <summary>
    /// Whether this refusal goes to the chain: the first of the three, or the first a minute or more after the last the chain took. The one admitted is settled by <see cref="Settle"/>.
    /// A refusal that waits on a writing and sees <paramref name="cancellationToken"/> cancelled gives up and stays out, leaving the minute to the next.
    /// </summary>
    internal async Task<bool> AdmitsAsync(long subject, string route, AccessRefusal reason, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        while (true)
        {
            Task writing;
            lock (gate)
            {
                if (held.TryGetValue((subject, route, reason), out var hold) && !hold.Settled.Task.IsCompleted)
                {
                    writing = hold.Settled.Task;
                }
                else if (hold is not null && now - hold.At < Window)
                {
                    return false;
                }
                else
                {
                    held[(subject, route, reason)] = new Hold(now, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
                    return true;
                }
            }

            try
            {
                await writing.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return false;
            }
        }
    }

    /// <summary>Ends the writing of the refusal admitted at <paramref name="at"/>: a minute the chain did not take is given back to the refusal that waits, or to the next.</summary>
    internal void Settle(long subject, string route, AccessRefusal reason, DateTimeOffset at, bool taken)
    {
        lock (gate)
        {
            if (!held.TryGetValue((subject, route, reason), out var hold) || hold.At != at)
            {
                return;
            }

            if (!taken)
            {
                _ = held.Remove((subject, route, reason));
            }

            _ = hold.Settled.TrySetResult();
        }
    }

    private sealed record Hold(DateTimeOffset At, TaskCompletionSource Settled);
}
