using System.Collections.Concurrent;
using System.Security.Cryptography;
using Core.Annotation.Suggesting;

namespace Core.Host.Marking;

/// <summary>
/// What each load of the form of annotation served, kept in memory under a random load for a working day: the person, the domain and the item or conversation it was served for, the suggestion
/// shown and the version of its mechanism. A load lost in a restart is unknown, and the label chosen on it is refused rather than written as created by the person.
/// </summary>
internal sealed class MarkingForms
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromHours(8);

    // shortcut: one entry per opening of the form until it expires, with no cap per person; cap it if the memory of the host ever grows from it.
    private readonly ConcurrentDictionary<string, (ServedForm Form, DateTimeOffset Until)> served = new(StringComparer.Ordinal);

    private readonly TimeProvider time;

    internal MarkingForms(TimeProvider time) => this.time = time;

    /// <summary>Keeps what the form served and gives the load that names it, after dropping the loads already expired.</summary>
    internal string Issue(ServedForm form)
    {
        var now = time.GetUtcNow();
        foreach (var expired in served.Where(entry => entry.Value.Until <= now))
        {
            _ = served.TryRemove(expired);
        }

        var load = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        served[load] = (form, now + Lifetime);
        return load;
    }

    /// <summary>What the load served, of the target asked, when it is known, unexpired, and was served to the same person for that target in the same domain; otherwise none.</summary>
    internal ServedForm? Of(string? load, ServedForm asked) =>
        load is not null && served.TryGetValue(load, out var kept) && time.GetUtcNow() < kept.Until
            && (kept.Form.Reader, kept.Form.Domain) == (asked.Reader, asked.Domain) && kept.Form.Serves(asked)
            ? kept.Form with { Item = asked.Item, Batch = asked.Batch }
            : null;
}

/// <summary>What one load of the form served.</summary>
/// <param name="Reader">The person of the session it was served to.</param>
/// <param name="Domain">The domain of the session.</param>
/// <param name="Item">The item the form is of; none when it is of a conversation.</param>
/// <param name="Batch">The conversation the form is of, which is a batch; none when it is of an item.</param>
internal sealed record ServedForm(long Reader, int Domain, long? Item, long? Batch = null)
{
    /// <summary>The clearance of the text of the item when the form was opened, which a span is written with; none when there was no text to read.</summary>
    public long? Clearance { get; init; }

    /// <summary>The suggestion shown; none when the mechanism suggested nothing.</summary>
    public Suggestion? Suggestion { get; init; }

    /// <summary>The version of the mechanism that suggested; none when nothing was suggested.</summary>
    public string? Version { get; init; }

    /// <summary>The material of the item, when the same form annotates it as a whole too; none when it does not.</summary>
    public long? Material { get; init; }

    /// <summary>The items read under the form, shared by every copy of what it served.</summary>
    public ReadItems Read { get; init; } = new();

    /// <summary>Whether the form is of the item or of the material asked.</summary>
    internal bool Serves(ServedForm asked) =>
        (Item, Batch) == (asked.Item, asked.Batch) || (asked is { Item: null, Batch: { } whole } && whole == Material);
}
