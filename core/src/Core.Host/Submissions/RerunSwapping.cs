using System.Globalization;
using Core.Ingestion.Deciding;
using Core.Ingestion.Pseudonymizing;
using Core.Ingestion.Sanitizing;
using Core.Persistence.Content;
using Core.Persistence.Content.Rerun;
using Core.Persistence.Content.Writing;

namespace Core.Host.Submissions;

/// <summary>
/// The swap of an item rerun (issue 102, F3): the new sanitized text is pseudonymized again with the map the item holds, each mention matched by its original and kind to the referent of the
/// marker it had, so that the item keeps its markers (decision 0057); a mention a step wrote over is matched, failing its original, by its text in the raw one, as the map holds a mention
/// no step changed. Each marker of the map is one referent, the author's when an entry of it stands for an author; a mention whose original the map does not hold takes the marker another
/// message of the conversation holds for it, when one does (issue 958), or is a referent of its own, which the same original met again and the names of its group share, drawn without
/// the markers another batch holds.
/// </summary>
internal static class RerunSwapping
{
    /// <summary>
    /// The pseudonymized text and the entries of the new map of the item, as the swap makes them of the new sanitized text with the markers of the map it holds and of the names the
    /// conversation gives, and the markers of other messages it took.
    /// </summary>
    /// <param name="swap">Writes the markers.</param>
    /// <param name="held">The item, its map and the markers another batch holds.</param>
    /// <param name="clean">The new sanitized text and the occurrences to pseudonymize in it.</param>
    /// <param name="names">What the conversation gives the names new to the item.</param>
    internal static (string Text, IReadOnlyList<NewMapEntry> Map, IReadOnlySet<string> Shared) Again(PseudonymSwap swap, RerunSource held, SanitizedText clean, ConversationNames names)
    {
        var own = held.Map ?? throw new ArgumentException("The item rerun holds no map.", nameof(held));
        List<NewMapEntry> map = [.. own, .. names.Shared.Select(name => new NewMapEntry(name.Value, name.Key.Original, false, OccurrenceDestination.Pseudonymize))];
        var author = own.FirstOrDefault(entry => entry.Author)?.Original;
        var byMarker = ReferentsOf(map, author);
        var byOriginal = new Dictionary<OriginalOfKind, Referent>();
        foreach (var entry in map.OrderBy(entry => entry.Author && string.Equals(entry.Original, author, StringComparison.Ordinal)))
        {
            _ = byOriginal.TryAdd(new OriginalOfKind(entry.Original, MarkerOf(entry.Marker).Kind), byMarker[entry.Marker]);
        }

        MatchRewritten(swap, held, clean, byOriginal);
        var known = byOriginal.Keys.ToHashSet();
        OriginalOfKind Key(DecidedOccurrence occurrence) => swap.NameOf(clean.Text, occurrence.Occurrence, occurrence.Occurrence.Kind, known.Contains);
        var groups = new Dictionary<int, Referent>();
        foreach (var key in clean.Pseudonyms.Select(Key).Where(key => !byOriginal.ContainsKey(key)))
        {
            var referent = Referent.Group(byMarker.Count + byOriginal.Count + 1);
            if (names.NewGroups.TryGetValue(key, out var group) && !groups.TryAdd(group, referent))
            {
                referent = groups[group];
            }

            byOriginal[key] = referent;
        }

        var request = new SwapRequest
        {
            Sanitized = clean.Text,
            Occurrences = [.. clean.Pseudonyms.Select(occurrence => new ReferredOccurrence(occurrence, byOriginal[Key(occurrence)]))],
            Author = author,
            ItemId = held.ItemId,
            Map = new ItemMap(held.ItemId, [.. map.Select(entry => new MapEntry(byMarker[entry.Marker], MarkerOf(entry.Marker), entry.Original))]),
        };
        var swapped = swap.Swap(request, marker => held.Taken.Contains(marker.Text));
        var shared = names.Shared.Values.Except(own.Select(entry => entry.Marker), StringComparer.Ordinal).ToHashSet(StringComparer.Ordinal);
        shared.IntersectWith(swapped.Entries.Select(entry => entry.Marker.Text));
        return (swapped.Text, [.. swapped.Entries.Select(entry => new NewMapEntry(entry.Marker.Text, entry.Original, entry.IsAuthor, OccurrenceDestination.Pseudonymize))], shared);
    }

    /// <summary>A mention a step wrote over takes the referent the map gives the text it has in the raw one, of the same kind, as the map holds a mention no step changed.</summary>
    private static void MatchRewritten(PseudonymSwap swap, RerunSource held, SanitizedText clean, Dictionary<OriginalOfKind, Referent> byOriginal)
    {
        foreach (var (mention, source) in clean.Pseudonyms.Zip(clean.Sources))
        {
            var kind = mention.Occurrence.Kind;
            if (byOriginal.TryGetValue(swap.NameOf(held.Raw, source, kind, byOriginal.ContainsKey), out var referent))
            {
                _ = byOriginal.TryAdd(swap.NameOf(clean.Text, mention.Occurrence, kind, byOriginal.ContainsKey), referent);
            }
        }
    }

    /// <summary>The referent of each marker of the map: the author of the message for its own, another author by an original of the marker, and a group for each of the rest.</summary>
    private static Dictionary<string, Referent> ReferentsOf(IReadOnlyList<NewMapEntry> map, string? author)
    {
        var referents = new Dictionary<string, Referent>(StringComparer.Ordinal);
        foreach (var marker in map.Select(entry => entry.Marker).Distinct(StringComparer.Ordinal))
        {
            var authors = map.Where(other => other.Author && string.Equals(other.Marker, marker, StringComparison.Ordinal)).Select(other => other.Original).ToList();
            referents[marker] = authors.Count == 0 ? Referent.Group(referents.Count + 1) : Referent.Author(authors.Find(name => string.Equals(name, author, StringComparison.Ordinal)) ?? authors[0]);
        }

        return referents;
    }

    /// <summary>The marker an entry holds, with its kind by its prefix.</summary>
    internal static Marker MarkerOf(string text)
    {
        var kind = Enum.GetValues<MarkerKind>().First(kind => text.StartsWith(MarkerKinds.Prefix(kind) + "_", StringComparison.Ordinal));
        return new Marker(kind, int.Parse(text.AsSpan(MarkerKinds.Prefix(kind).Length + 1), NumberStyles.None, CultureInfo.InvariantCulture));
    }
}
