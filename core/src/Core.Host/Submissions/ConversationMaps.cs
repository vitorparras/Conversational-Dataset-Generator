using System.Security.Cryptography;
using System.Text;
using Core.Ingestion.Pseudonymizing;
using Core.Persistence.Content.Rerun;

namespace Core.Host.Submissions;

/// <summary>
/// The markers the maps of the other messages of a conversation give to the names new to a message (issue 958): the maps open in the order the messages came in, each with its event,
/// until each name has a pair of the same original and kind. What is kept of a map holds no name: the digest of each original and kind, with its marker.
/// </summary>
internal sealed class ConversationMaps
{
    /// <summary>How many maps are kept, as digests, before they are let go.</summary>
    private const int Remembered = 1024;

    private readonly Dictionary<long, IReadOnlyDictionary<string, string>> kept = [];

    /// <summary>The digest of a name and its kind, so that the maps kept hold no name.</summary>
    internal static string Digest((string Original, MarkerKind Kind) name) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{(int)name.Kind}:{name.Original}")));

    /// <summary>The pairs the maps of the other messages give to the names, and the maps opened for them; none when a map did not open.</summary>
    /// <param name="reading">What opens the maps.</param>
    /// <param name="item">The item and its batch.</param>
    /// <param name="fresh">The names new to the item, by their original and kind, each once.</param>
    /// <param name="cancellationToken">Cancels the readings.</param>
    internal async Task<FoundNames?> FoundAsync(
        BatchReading reading, (long ItemId, RerunBatch Layout) item, IReadOnlyList<(string Original, MarkerKind Kind)> fresh, CancellationToken cancellationToken)
    {
        var found = new FoundNames(fresh);
        var others = item.Layout.Items.Where(other => other.ItemId != item.ItemId).Select(other => other.MapId).OfType<long>().ToList();
        for (var at = 0; at < others.Count && !found.Complete; at++)
        {
            if (await DigestsAsync(reading, others[at], found, cancellationToken).ConfigureAwait(false) is not { } digests)
            {
                return null;
            }

            found.Pair(digests);
        }

        return found;
    }

    /// <summary>The marker of each entry of the map, by the digest of its original and kind, opened now when it was not kept; none when it did not open.</summary>
    private async Task<IReadOnlyDictionary<string, string>?> DigestsAsync(BatchReading reading, long mapId, FoundNames found, CancellationToken cancellationToken)
    {
        if (kept.TryGetValue(mapId, out var known))
        {
            return known;
        }

        if (await found.EntriesAsync(reading, mapId, cancellationToken).ConfigureAwait(false) is not { } entries)
        {
            return null;
        }

        var digests = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var entry in entries.OrderBy(entry => entry.Author))
        {
            _ = digests.TryAdd(Digest((entry.Original, MessageFacts.KindOf(entry.Marker))), entry.Marker);
        }

        if (kept.Count >= Remembered)
        {
            kept.Clear();
        }

        kept[mapId] = digests;
        return digests;
    }
}
