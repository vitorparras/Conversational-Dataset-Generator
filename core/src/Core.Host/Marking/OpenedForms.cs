using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace Core.Host.Marking;

/// <summary>
/// The openings of the form on the screen, kept in memory for a working day: the page carries only a random opening, and the load of the form stays here with the person, the domain
/// and the item it was shown for. An opening lost in a restart is unknown, and the screen gives the form back with what was marked and a new one.
/// </summary>
internal sealed class OpenedForms
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromHours(8);

    // shortcut: one entry per page shown until it expires, with no cap per person; cap it if the memory of the host ever grows from it.
    private readonly ConcurrentDictionary<string, (ServedForm Target, OpenedForm Form, DateTimeOffset Until)> opened = new(StringComparer.Ordinal);

    private readonly TimeProvider time;

    internal OpenedForms(TimeProvider time) => this.time = time;

    /// <summary>Keeps the load the form was served with and gives the opening that names it, after dropping the openings already expired.</summary>
    internal string Open(ServedForm target, string load)
    {
        var now = time.GetUtcNow();
        foreach (var expired in opened.Where(entry => entry.Value.Until <= now))
        {
            _ = opened.TryRemove(expired);
        }

        var opening = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        opened[opening] = (target, new OpenedForm(load), now + Lifetime);
        return opening;
    }

    /// <summary>The form opened, when it is known, unexpired, and was shown to the same person for the same item of the same domain; otherwise none.</summary>
    internal OpenedForm? Of(string? opening, ServedForm asked) =>
        opening is not null && opened.TryGetValue(opening, out var kept) && time.GetUtcNow() < kept.Until
            && (kept.Target.Reader, kept.Target.Domain, kept.Target.Item) == (asked.Reader, asked.Domain, asked.Item)
            ? kept.Form
            : null;
}
