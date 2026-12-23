using System.Security.Cryptography;

namespace Core.Host.Marking;

/// <summary>
/// What the forms handed out keep in memory, each entry named by a random token, for a working day: the entry is known only to the person and for the target it was kept for, and a person
/// has a bounded number of them, so that the memory of the host does not grow with how often a form is opened.
/// </summary>
internal sealed class FormTokens<T>
    where T : class
{
    /// <summary>How many entries a person keeps; one more drops the oldest, which then answers as an expired one.</summary>
    private const int Limit = 100;

    private static TimeSpan Lifetime => TimeSpan.FromHours(8);

    private readonly Lock turn = new();

    private readonly List<Kept> entries = [];

    private readonly TimeProvider time;

    internal FormTokens(TimeProvider time) => this.time = time;

    /// <summary>Keeps the value for the person and the target and gives the token that names it, after dropping what expired and the oldest of a person at the limit.</summary>
    internal string Keep(ServedForm target, T value)
    {
        var token = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        lock (turn)
        {
            var now = time.GetUtcNow();
            _ = entries.RemoveAll(entry => entry.Until <= now);
            if (entries.Count(entry => entry.Target.Reader == target.Reader) >= Limit)
            {
                entries.RemoveAt(entries.FindIndex(entry => entry.Target.Reader == target.Reader));
            }

            entries.Add(new Kept(token, target, value, now + Lifetime));
        }

        return token;
    }

    /// <summary>The value the token names, when it is known, unexpired, and was kept for the same person and the same target of the same domain; otherwise none.</summary>
    internal T? Of(string? token, ServedForm asked)
    {
        lock (turn)
        {
            return entries.Find(entry => entry.Token == token) is { } kept && time.GetUtcNow() < kept.Until && kept.Target.Serves(asked) ? kept.Value : null;
        }
    }

    /// <summary>The value the token names, whatever its target, when it is known, unexpired, and was kept for the same person; otherwise none.</summary>
    internal T? OfReader(string? token, long reader)
    {
        lock (turn)
        {
            return entries.Find(entry => entry.Token == token) is { } kept && time.GetUtcNow() < kept.Until && kept.Target.Reader == reader ? kept.Value : null;
        }
    }

    /// <summary>The token of every unexpired entry kept for the same person and the same target of the same domain.</summary>
    internal IReadOnlyList<string> TokensOf(ServedForm asked)
    {
        lock (turn)
        {
            var now = time.GetUtcNow();
            return [.. entries.Where(entry => now < entry.Until && entry.Target.Serves(asked)).Select(entry => entry.Token)];
        }
    }

    /// <summary>Every unexpired value kept for the same person and the same target of the same domain.</summary>
    internal IReadOnlyList<T> AllOf(ServedForm asked)
    {
        lock (turn)
        {
            var now = time.GetUtcNow();
            return [.. entries.Where(entry => now < entry.Until && entry.Target.Serves(asked)).Select(entry => entry.Value)];
        }
    }

    private sealed record Kept(string Token, ServedForm Target, T Value, DateTimeOffset Until);
}
