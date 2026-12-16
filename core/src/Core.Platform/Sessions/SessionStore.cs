using System.Security.Cryptography;

namespace Core.Platform.Sessions;

/// <summary>
/// The sessions of the people who entered, kept in memory and nowhere else: a restart ends them all. Closing a session, or letting it pass
/// either limit, removes it here, so an identifier presented afterwards is refused because the store does not know it, whatever the client kept.
/// Of a session that passed a limit only the identifier stays, for <see cref="ExpiredKept"/>, so the entry can say that it expired, and say it of no other.
/// The identifier is 256 random bits and is never written to a log or an exception.
/// </summary>
public sealed class SessionStore
{
    private const int IdentifierBytes = 32;
    private static readonly TimeSpan ExpiredKept = TimeSpan.FromDays(7);

    private readonly Lock gate = new();
    private readonly Dictionary<string, Entry> sessions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateTimeOffset> expired = new(StringComparer.Ordinal);
    private readonly SessionLifetimes lifetimes;
    private readonly TimeProvider clock;

    /// <summary>The store whose sessions last as the lifetimes say, by the clock given.</summary>
    /// <param name="lifetimes">How long a session lasts idle and at most.</param>
    /// <param name="clock">The clock the limits are measured by.</param>
    public SessionStore(SessionLifetimes lifetimes, TimeProvider clock)
    {
        this.lifetimes = lifetimes;
        this.clock = clock;
    }

    /// <summary>Starts a session for the person and returns the identifier that names it.</summary>
    public string Open(long personId) => Open(personId, SessionDevice.Unknown);

    /// <summary>Starts a session for the person, keeping with it only the short description of the device; it goes when the session does.</summary>
    public string Open(long personId, string device)
    {
        var now = clock.GetUtcNow();
        var identifier = NewIdentifier();
        lock (gate)
        {
            Forget(now);
            sessions[identifier] = new Entry(personId, now, now, NewIdentifier(), device);
        }

        return identifier;
    }

    /// <summary>The person the session belongs to, with its inactivity limit started again; null when the identifier is unknown, was closed or passed a limit, which also removes it.</summary>
    public long? Resolve(string? identifier)
    {
        if (identifier is null)
        {
            return null;
        }

        var now = clock.GetUtcNow();
        lock (gate)
        {
            if (!sessions.TryGetValue(identifier, out var entry))
            {
                return null;
            }

            if (Passed(entry, now))
            {
                Expire(identifier, now);
                return null;
            }

            sessions[identifier] = entry with { LastActivity = now };
            return entry.PersonId;
        }
    }

    /// <summary>
    /// Whether the identifier names a session that passed a limit; not one that is open, was closed or is unknown to the store. Asking does not use the session: no inactivity limit starts again.
    /// </summary>
    public bool HasExpired(string? identifier)
    {
        if (identifier is null)
        {
            return false;
        }

        var now = clock.GetUtcNow();
        lock (gate)
        {
            return expired.ContainsKey(identifier) || (sessions.TryGetValue(identifier, out var entry) && Passed(entry, now));
        }
    }

    /// <summary>Ends the session; an identifier the store does not know is left alone.</summary>
    public void Close(string? identifier)
    {
        if (identifier is null)
        {
            return;
        }

        lock (gate)
        {
            _ = sessions.Remove(identifier);
        }
    }

    /// <summary>Ends every session of the person, so that an identifier they hold is refused from then on; the person may have none. Returns how many it ended.</summary>
    public int CloseOf(long personId)
    {
        lock (gate)
        {
            var open = sessions.Where(session => session.Value.PersonId == personId).Select(session => session.Key).ToList();
            foreach (var identifier in open)
            {
                _ = sessions.Remove(identifier);
            }

            return open.Count;
        }
    }

    /// <summary>
    /// Ends the session if it started before the instant that lies the time given back from now on the clock of the store, as a revocation of a grant asks of a session opened before it,
    /// measured by the database as a time ago so the two clocks never meet; returns whether it ended one.
    /// </summary>
    public bool CloseOpenedBefore(string? identifier, TimeSpan ago)
    {
        if (identifier is null)
        {
            return false;
        }

        lock (gate)
        {
            return sessions.TryGetValue(identifier, out var entry) && entry.Start < clock.GetUtcNow() - ago && sessions.Remove(identifier);
        }
    }

    /// <summary>
    /// The sessions of the person that are still open, the oldest first, with the one that asked marked as current. Reading them does not use them: no inactivity limit starts again.
    /// Only the listing identifier of each leaves, never the identifier of the session.
    /// </summary>
    public IReadOnlyList<SessionListing> ListOf(long personId, string? currentIdentifier)
    {
        var now = clock.GetUtcNow();
        lock (gate)
        {
            Forget(now);
            var listed = sessions
                .Where(session => session.Value.PersonId == personId)
                .OrderBy(session => session.Value.Start)
                .Select(session => new SessionListing(
                    session.Value.ListingId,
                    session.Value.Start,
                    session.Value.LastActivity,
                    string.Equals(session.Key, currentIdentifier, StringComparison.Ordinal),
                    session.Value.Device))
                .ToList();
            return listed;
        }
    }

    /// <summary>
    /// Ends the session of the person that the listing identifier names, so that it is refused from then on; false when the person has none by that identifier,
    /// which is also the answer for the identifier of another person's session.
    /// </summary>
    public bool CloseListed(long personId, string? listingId)
    {
        if (listingId is null)
        {
            return false;
        }

        lock (gate)
        {
            var found = sessions.Where(session => session.Value.PersonId == personId && string.Equals(session.Value.ListingId, listingId, StringComparison.Ordinal)).ToList();
            foreach (var session in found)
            {
                _ = sessions.Remove(session.Key);
            }

            return found.Count > 0;
        }
    }

    /// <summary>Ends every session of the person but the one given, and says how many it ended; the one given stays even if the store does not know it.</summary>
    public int CloseOthersOf(long personId, string? keptIdentifier)
    {
        lock (gate)
        {
            var others = sessions
                .Where(session => session.Value.PersonId == personId && !string.Equals(session.Key, keptIdentifier, StringComparison.Ordinal))
                .Select(session => session.Key)
                .ToList();
            foreach (var identifier in others)
            {
                _ = sessions.Remove(identifier);
            }

            return others.Count;
        }
    }

    /// <summary>Keeps with the session the domain of work the person chose, which goes when the session does; an identifier the store does not know is left alone.</summary>
    public void Choose(string? identifier, string domain)
    {
        if (identifier is null)
        {
            return;
        }

        lock (gate)
        {
            if (sessions.TryGetValue(identifier, out var entry))
            {
                sessions[identifier] = entry with { Domain = domain };
            }
        }
    }

    /// <summary>The domain of work chosen in the session; null when none was chosen or the store does not know the identifier. Reading it does not use the session.</summary>
    public string? DomainOf(string? identifier)
    {
        if (identifier is null)
        {
            return null;
        }

        lock (gate)
        {
            return sessions.TryGetValue(identifier, out var entry) ? entry.Domain : null;
        }
    }

    private static string NewIdentifier() => Convert.ToHexString(RandomNumberGenerator.GetBytes(IdentifierBytes));

    private bool Passed(Entry entry, DateTimeOffset now) => now - entry.LastActivity > lifetimes.Idle || now - entry.Start > lifetimes.Absolute;

    private void Forget(DateTimeOffset now)
    {
        foreach (var identifier in sessions.Where(session => Passed(session.Value, now)).Select(session => session.Key).ToList())
        {
            Expire(identifier, now);
        }

        foreach (var identifier in expired.Where(session => now - session.Value > ExpiredKept).Select(session => session.Key).ToList())
        {
            _ = expired.Remove(identifier);
        }
    }

    private void Expire(string identifier, DateTimeOffset now)
    {
        _ = sessions.Remove(identifier);
        expired[identifier] = now;
    }

    private sealed record Entry(long PersonId, DateTimeOffset Start, DateTimeOffset LastActivity, string ListingId, string Device, string? Domain = null);
}
