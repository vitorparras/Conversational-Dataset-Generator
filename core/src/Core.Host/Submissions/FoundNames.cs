using Core.Ingestion.Pseudonymizing;
using Core.Persistence.Content.Writing;

namespace Core.Host.Submissions;

/// <summary>The names new to a message, the markers the maps of the other messages gave them, and the entries of the maps opened for them, so that none opens twice.</summary>
internal sealed class FoundNames
{
    private readonly Dictionary<long, IReadOnlyList<NewMapEntry>> opened = [];

    private readonly IReadOnlyList<(string Original, MarkerKind Kind)> fresh;

    /// <summary>The names new to the message, none paired yet.</summary>
    /// <param name="fresh">The names new to the message, by their original and kind, each once.</param>
    internal FoundNames(IReadOnlyList<(string Original, MarkerKind Kind)> fresh)
    {
        this.fresh = fresh;
    }

    /// <summary>The names new to the message.</summary>
    internal IReadOnlyList<(string Original, MarkerKind Kind)> Fresh => fresh;

    /// <summary>The marker each name paired took, by its original and kind.</summary>
    internal Dictionary<(string Original, MarkerKind Kind), string> Shared { get; } = [];

    /// <summary>Whether every name has its pair.</summary>
    internal bool Complete => Shared.Count == fresh.Count;

    /// <summary>Pairs the names left with the markers of the map, by the digests of their originals and kinds.</summary>
    internal void Pair(IReadOnlyDictionary<string, string> digests)
    {
        var pairs = fresh.Where(name => !Shared.ContainsKey(name)).Select(name => (Name: name, Marker: digests.GetValueOrDefault(ConversationMaps.Digest(name)))).ToList();
        foreach (var (name, marker) in pairs.Where(pair => pair.Marker is not null))
        {
            Shared[name] = marker!;
        }
    }

    /// <summary>The entries of the map, opened already or opened now; empty for a message with no map, and none when it did not open.</summary>
    internal async Task<IReadOnlyList<NewMapEntry>?> EntriesAsync(BatchReading reading, long? map, CancellationToken cancellationToken)
    {
        if (map is not { } mapId)
        {
            return [];
        }

        if (opened.TryGetValue(mapId, out var entries))
        {
            return entries;
        }

        var read = await reading.Map(mapId, cancellationToken).ConfigureAwait(false);
        if (read is not null)
        {
            opened[mapId] = read;
        }

        return read;
    }
}
