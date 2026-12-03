using System.Security.Cryptography;
using System.Text;
using Core.Boundary.Contracts;
using Core.Ingestion.Sanitizing;

namespace Core.Ingestion.Pseudonymizing;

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

    /// <summary>The digest of each name in the text the steps in force make, with the marker the map holds for it as the raw text has it.</summary>
    internal IReadOnlyList<(string Name, string Marker)> Produced { get; init; } = [];

    /// <summary>
    /// What the message holds, read against the answer of the service for the texts of its conversation and the steps in force; a pseudonym gives its original in the text they make
    /// and in the raw one, as the map holds a name no step changed.
    /// </summary>
    internal static MessageFacts Of(MessageText message, ItemAnalysisResponse answer, (SanitizationRerun Steps, PseudonymSwap Swap) work)
    {
        var facts = new MessageFacts(message.ItemId, [], new HashSet<MarkerKind>(), true) { Author = AuthorOf(message, answer, work.Swap.Boundaries) };
        if (message.Stored is not { } stored
            || OccurrencePairing.Paired(stored, answer.Occurrences, message.Position) is not { } paired
            || work.Steps.Rerun(message.Raw, stored, null).Result.Sanitized is not { } produced)
        {
            return facts;
        }

        var markers = new Dictionary<OriginalOfKind, string>();
        foreach (var entry in message.Map.OrderBy(entry => entry.Author))
        {
            _ = markers.TryAdd(new OriginalOfKind(entry.Original, entry.Kind), entry.Marker);
        }

        OriginalOfKind Name(string text, Occurrence occurrence, string kind) => new(work.Swap.Original(text, occurrence), MarkerKinds.Of(kind)!.Value);
        var names = produced.Pseudonyms.Select(pseudonym => pseudonym.Occurrence)
            .Zip(produced.Sources, (made, source) => (Made: Name(produced.Text, made, made.Kind), Raw: Name(message.Raw, source, made.Kind))).ToList();
        names.FindAll(name => markers.ContainsKey(name.Made)).ForEach(name => _ = markers.TryAdd(name.Raw, markers[name.Made]));
        List<NamedMention> named = [];
        foreach (var held in paired)
        {
            if (MarkerKinds.Of(held.Occurrence.Kind) is { } kind && markers.TryGetValue(new OriginalOfKind(work.Swap.Original(message.Raw, held.Occurrence), kind), out var marker))
            {
                named.Add(new NamedMention(held.Group!.Value, held.Occurrence.Start, marker, kind));
            }
        }

        var given = names.SelectMany(name => new[] { name.Made, name.Raw }).ToHashSet();
        var orphans = message.Map.Where(entry => !entry.Author && !given.Contains(new OriginalOfKind(entry.Original, entry.Kind))).Select(entry => entry.Kind).ToHashSet();
        var kept = names.Where(name => markers.ContainsKey(name.Raw)).Select(name => (ConversationMaps.Digest(name.Made), markers[name.Raw]));
        return facts with { Named = named, Orphans = orphans, Unknown = false, Produced = [.. kept] };
    }

    /// <summary>The group of each name of the message, by its kind and original in the text the steps make; none when an occurrence has no pair or the steps refuse it.</summary>
    internal static Dictionary<OriginalOfKind, int>? GroupsOf(MessageText message, ItemAnalysisResponse answer, (SanitizationRerun Steps, PseudonymSwap Swap) work)
    {
        if (message.Stored is not { } stored
            || OccurrencePairing.Paired(stored, answer.Occurrences, message.Position) is not { } paired
            || work.Steps.Rerun(message.Raw, paired, null).Result.Sanitized is not { } produced)
        {
            return null;
        }

        var groups = new Dictionary<OriginalOfKind, int>();
        foreach (var mention in produced.Pseudonyms)
        {
            _ = groups.TryAdd(new OriginalOfKind(work.Swap.Original(produced.Text, mention.Occurrence), MarkerKinds.Of(mention.Occurrence.Kind)!.Value), mention.Group!.Value);
        }

        return groups;
    }

    /// <summary>The digest of a name, regardless of case and accents, so that the facts kept hold no name.</summary>
    /// <param name="name">The name.</param>
    /// <param name="boundaries">Reads the name by code points.</param>
    internal static string NameDigest(string name, ITextBoundaries boundaries) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(NameFolding.Folded(name, boundaries).ToUpperInvariant())));

    /// <summary>How many mentions and orphans, and whether it is unknown; never a marker.</summary>
    public override string ToString() => $"MessageFacts {{ ItemId = {ItemId}, Named = {Named.Count}, Orphans = {Orphans.Count}, Unknown = {Unknown} }}";

    private static AuthorFacts? AuthorOf(MessageText message, ItemAnalysisResponse answer, ITextBoundaries boundaries)
    {
        if (message.Map.FirstOrDefault(entry => entry.Author) is not { } author)
        {
            return null;
        }

        var group = answer.AuthorGroups.FirstOrDefault(found => string.Equals(found.Author, author.Original, StringComparison.Ordinal))?.Group;
        return new AuthorFacts(group, author.Marker, NameDigest(author.Original, boundaries));
    }
}
