using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Core.Boundary.Contracts;
using Core.Ingestion.Pseudonymizing;
using Core.Ingestion.Sanitizing;
using Core.Persistence.Content;
using Core.Persistence.Content.Writing;

namespace Core.Host.Submissions;

/// <summary>A message of a conversation as the rerun opened it: the item, its position among the texts asked, its raw text, its occurrences and the entries of its map.</summary>
internal sealed record MessageText(long ItemId, int Position, string Raw, IReadOnlyList<ItemOccurrence>? Occurrences, IReadOnlyList<NewMapEntry> Map)
{
    /// <summary>The author of the message, the original of the first entry of its map that stands for an author; none when no entry does.</summary>
    internal string? Author => Map.FirstOrDefault(entry => entry.Author)?.Original;

    /// <summary>The item and the position; never a text.</summary>
    public override string ToString() => $"MessageText {{ ItemId = {ItemId}, Position = {Position} }}";
}

/// <summary>A mention of a message the service put in a group, with the marker the message holds for it.</summary>
internal sealed record NamedMention(int Group, int Start, string Marker, MarkerKind Kind);

/// <summary>The author of a message: its group in the answer, none when the answer gives none, its marker and the digest of its name, lowercase and without accents.</summary>
internal sealed record AuthorFacts(int? Group, string Marker, string Name);

/// <summary>
/// What a message of a conversation holds for the names new to an item rerun (issue 958), with no text: the mentions its map holds a marker for, each with its group; the kinds of the
/// entries of its map the steps in force no longer give, its orphans, which may hold a new name under another spelling; and whether it could not be read against the answer.
/// </summary>
/// <param name="ItemId">The item of the message.</param>
/// <param name="Named">The mentions of the message its map holds a marker for, each with its group.</param>
/// <param name="Orphans">The kinds of the entries of its map, the author's aside, whose original and kind no pseudonym the steps in force give the message produces.</param>
/// <param name="Unknown">Whether its occurrences were never decided, have no pair in the answer or are refused by the steps, so that it may hold any person.</param>
internal sealed record MessageFacts(long ItemId, IReadOnlyList<NamedMention> Named, IReadOnlySet<MarkerKind> Orphans, bool Unknown)
{
    /// <summary>The author of the message; none when its map holds no author.</summary>
    internal AuthorFacts? Author { get; init; }

    /// <summary>What the message holds, read against the answer of the service for the texts of its conversation and the steps in force.</summary>
    internal static MessageFacts Of(MessageText message, ItemAnalysisResponse answer, (SanitizationRerun Steps, PseudonymSwap Swap) work)
    {
        var facts = new MessageFacts(message.ItemId, [], new HashSet<MarkerKind>(), true) { Author = AuthorOf(message, answer) };
        if (DecidedItemTexts.Held(message.Occurrences) is not { } stored
            || OccurrencePairing.Paired(stored, answer.Occurrences, message.Position) is not { } paired
            || work.Steps.Rerun(message.Raw, stored, null).Result.Sanitized is not { } produced)
        {
            return facts;
        }

        var markers = new Dictionary<(string, MarkerKind), string>();
        foreach (var entry in message.Map.OrderBy(entry => entry.Author))
        {
            _ = markers.TryAdd((entry.Original, KindOf(entry.Marker)), entry.Marker);
        }

        List<NamedMention> named = [];
        foreach (var held in paired)
        {
            if (MarkerKinds.Of(held.Occurrence.Kind) is { } kind && markers.TryGetValue((work.Swap.Original(message.Raw, held.Occurrence), kind), out var marker))
            {
                named.Add(new NamedMention(held.Group!.Value, held.Occurrence.Start, marker, kind));
            }
        }

        var given = produced.Pseudonyms.Select(pseudonym => (work.Swap.Original(produced.Text, pseudonym.Occurrence), MarkerKinds.Of(pseudonym.Occurrence.Kind))).ToHashSet();
        var orphans = message.Map.Where(entry => !entry.Author && !given.Contains((entry.Original, KindOf(entry.Marker)))).Select(entry => KindOf(entry.Marker)).ToHashSet();
        return facts with { Named = named, Orphans = orphans, Unknown = false };
    }

    /// <summary>The group of each name of the message, by its original and kind, as the answer gives it; none when an occurrence of it has no pair.</summary>
    internal static Dictionary<(string Original, MarkerKind Kind), int>? GroupsOf(MessageText message, ItemAnalysisResponse answer, PseudonymSwap swap)
    {
        if (DecidedItemTexts.Held(message.Occurrences) is not { } stored || OccurrencePairing.Paired(stored, answer.Occurrences, message.Position) is not { } paired)
        {
            return null;
        }

        var groups = new Dictionary<(string, MarkerKind), int>();
        foreach (var held in paired.Where(held => MarkerKinds.Of(held.Occurrence.Kind) is not null))
        {
            _ = groups.TryAdd((swap.Original(message.Raw, held.Occurrence), MarkerKinds.Of(held.Occurrence.Kind)!.Value), held.Group!.Value);
        }

        return groups;
    }

    /// <summary>The digest of a name, regardless of case and accents, so that the facts kept hold no name.</summary>
    internal static string NameDigest(string name)
    {
        var bare = string.Concat(name.Normalize(NormalizationForm.FormD).Where(letter => CharUnicodeInfo.GetUnicodeCategory(letter) != UnicodeCategory.NonSpacingMark));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(bare.Normalize(NormalizationForm.FormC).ToUpperInvariant())));
    }

    /// <summary>The kind of a marker, by its prefix.</summary>
    internal static MarkerKind KindOf(string marker) => RerunSwapping.MarkerOf(marker).Kind;

    /// <summary>How many mentions and orphans, and whether it is unknown; never a marker.</summary>
    public override string ToString() => $"MessageFacts {{ ItemId = {ItemId}, Named = {Named.Count}, Orphans = {Orphans.Count}, Unknown = {Unknown} }}";

    private static AuthorFacts? AuthorOf(MessageText message, ItemAnalysisResponse answer)
    {
        if (message.Map.FirstOrDefault(entry => entry.Author) is not { } author)
        {
            return null;
        }

        var group = answer.AuthorGroups.FirstOrDefault(found => string.Equals(found.Author, author.Original, StringComparison.Ordinal))?.Group;
        return new AuthorFacts(group, author.Marker, NameDigest(author.Original));
    }
}
