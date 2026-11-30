using Core.Boundary.Contracts;
using Core.Ingestion.Pseudonymizing;
using Core.Persistence.Content.Rerun;

namespace Core.Host.Submissions;

/// <summary>
/// The marker each name new to a message takes in its group (issue 958, decision 0060): the one its message holds in the group, of the same kind; for a person, the one of the author
/// of the group; or the one of the first message of the group that holds one, of the same kind. A name with none takes one new marker for its group, but is refused when a message may
/// hold the person under another spelling: one that could not be read, one with an orphan of its kind, or, for a person, an author of the same name, lowercase and without accents.
/// </summary>
internal static class ConversationDecision
{
    private static readonly RerunAnswer Refused = new(null, RerunRefusal.PseudonymWithoutPair);

    /// <summary>The markers of the names new to the message and the groups of those that take a new one; or the refusal.</summary>
    /// <param name="messages">The message rerun, and what every message of the conversation holds, in the order they came in.</param>
    /// <param name="answer">The answer of the service for the texts of the conversation.</param>
    /// <param name="swap">Slices the originals.</param>
    /// <param name="found">The names new to the message and the markers the maps gave already.</param>
    internal static (ConversationNames? Names, RerunAnswer? Settled) Decided(
        (MessageText Own, IReadOnlyList<MessageFacts> All) messages,
        ItemAnalysisResponse answer,
        PseudonymSwap swap,
        (IReadOnlyList<(string Original, MarkerKind Kind)> Fresh, IReadOnlyDictionary<(string Original, MarkerKind Kind), string> Shared) found)
    {
        var (own, all) = messages;
        if (MessageFacts.GroupsOf(own, answer, swap) is not { } groups)
        {
            return (null, Refused);
        }

        var shared = new Dictionary<(string Original, MarkerKind Kind), string>(found.Shared);
        var fresh = new Dictionary<(string Original, MarkerKind Kind), int>();
        foreach (var name in found.Fresh.Where(name => !shared.ContainsKey(name)))
        {
            if (!groups.TryGetValue(name, out var group))
            {
                return (null, Refused);
            }

            if (MarkerOf(name.Kind, group, (own.ItemId, all)) is { } marker)
            {
                shared[name] = marker;
            }
            else if (MayHold(name, all))
            {
                return (null, Refused);
            }
            else
            {
                fresh[name] = group;
            }
        }

        return (new ConversationNames(shared, fresh), null);
    }

    /// <summary>The marker of the group, of the kind: the message's own, the author's for a person, or the first message's; none when the group holds none.</summary>
    private static string? MarkerOf(MarkerKind kind, int group, (long Own, IReadOnlyList<MessageFacts> All) messages)
    {
        var (own, all) = messages;
        bool InGroup(NamedMention mention) => mention.Group == group && mention.Kind == kind;
        return all.First(facts => facts.ItemId == own).Named.FirstOrDefault(InGroup)?.Marker
            ?? (kind == MarkerKind.Person ? all.Select(facts => facts.Author).FirstOrDefault(author => author?.Group == group)?.Marker : null)
            ?? all.Where(facts => facts.ItemId != own).SelectMany(facts => facts.Named.Where(InGroup).OrderBy(mention => mention.Start)).FirstOrDefault()?.Marker;
    }

    /// <summary>Whether a message may hold the person of the name under another spelling.</summary>
    private static bool MayHold((string Original, MarkerKind Kind) name, IReadOnlyList<MessageFacts> all)
    {
        if (all.Any(facts => facts.Unknown || facts.Orphans.Contains(name.Kind)))
        {
            return true;
        }

        var digest = MessageFacts.NameDigest(name.Original);
        return name.Kind == MarkerKind.Person && all.Any(facts => string.Equals(facts.Author?.Name, digest, StringComparison.Ordinal));
    }
}
