namespace Core.Host.Marking;

/// <summary>The last sending of the draft that arrived from each page, for the page loaded next to wait for the one the browser says it made.</summary>
internal sealed class DraftArrivals
{
    private readonly Lock turn = new();

    private readonly RecentPages<string, long> lastOf = new();

    private TaskCompletionSource next = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Whether the sending of the place given, or a later one of its page, arrived.</summary>
    internal bool Has(DraftOrder.Place place) => LastOf(place.Page) >= place.Number;

    /// <summary>Whether a later sending of its page arrived.</summary>
    internal bool HasAfter(DraftOrder.Place place) => LastOf(place.Page) > place.Number;

    /// <summary>Counts the sending as arrived, whatever becomes of it.</summary>
    internal void Add(DraftOrder.Place place)
    {
        TaskCompletionSource arrived;
        lock (turn)
        {
            lastOf.Set(place.Page, lastOf.TryGetValue(place.Page, out var before) ? Math.Max(place.Number, before) : place.Number);
            (arrived, next) = (next, new(TaskCreationOptions.RunContinuationsAsynchronously));
        }

        arrived.SetResult();
    }

    /// <summary>Waits for the sending, up to the limit, and tells whether it arrived.</summary>
    internal async Task<bool> WaitAsync(DraftOrder.Place place, TimeSpan limit, CancellationToken cancellationToken)
    {
        using var ends = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        ends.CancelAfter(limit);
        while (true)
        {
            Task arrival;
            lock (turn)
            {
                arrival = next.Task;
            }

            if (Has(place))
            {
                return true;
            }

            if (ends.IsCancellationRequested)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return false;
            }

            await arrival.WaitAsync(ends.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private long? LastOf(string page)
    {
        lock (turn)
        {
            return lastOf.TryGetValue(page, out var number) ? number : null;
        }
    }
}
