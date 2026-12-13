namespace Core.Host.Endpoints;

/// <summary>Admits to the chain at most one refusal of a person, a route and a reason each minute; the others go only to the log. A minute counts only a refusal the chain took.</summary>
internal sealed class RefusalMinute
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    // shortcut: an entry is never dropped; it grows to people × routes × reasons at most, so drop the old ones if that ever counts.
    private readonly Dictionary<(long Subject, string Route, AccessRefusal Reason), DateTimeOffset> admitted = [];
    private readonly Lock gate = new();

    /// <summary>Whether this refusal goes to the chain: the first of the three, or the first a minute or more after the last that went.</summary>
    internal bool Admits(long subject, string route, AccessRefusal reason, DateTimeOffset now)
    {
        lock (gate)
        {
            if (admitted.TryGetValue((subject, route, reason), out var last) && now - last < Window)
            {
                return false;
            }

            admitted[(subject, route, reason)] = now;
            return true;
        }
    }

    /// <summary>Gives back the minute admitted at <paramref name="at"/>, whose refusal the chain did not take; a minute admitted after it stays.</summary>
    internal void Release(long subject, string route, AccessRefusal reason, DateTimeOffset at)
    {
        lock (gate)
        {
            if (admitted.TryGetValue((subject, route, reason), out var last) && last == at)
            {
                _ = admitted.Remove((subject, route, reason));
            }
        }
    }
}
