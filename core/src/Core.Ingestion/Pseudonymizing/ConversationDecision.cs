using Core.Boundary.Contracts;
using Core.Ingestion.Sanitizing;

namespace Core.Ingestion.Pseudonymizing;

/// <summary>
/// The marker each name new to a message takes (issue 958, decision 0060): the one a message holds for the same name as the steps in force write it; or, in its group and of the
/// same kind, the one its message holds; for a person, the one of the author
/// of the group; or the one of the first message of the group that holds one, of the same kind. A name with none takes one new marker for its group, but is refused when a message may
/// hold the person under another spelling: one that could not be read, one with an orphan of its kind, or, for a person, an author of the same name regardless of case and accents.
/// </summary>
internal static class ConversationDecision
{
    /// <summary>The markers of the names new to the message and the groups of those that take a new one; none when the message is refused.</summary>
    /// <param name="own">The message rerun.</param>
    /// <param name="all">What every message of the conversation holds, in the order they came in.</param>
    /// <param name="answer">The answer of the service for the texts of the conversation.</param>
    /// <param name="steps">The rerun of the steps in force.</param>
    /// <param name="swap">The swap, which slices the originals.</param>
    /// <param name="freshNames">The names new to the message.</param>
    /// <param name="sharedMarkers">The markers the maps gave already.</param>
    internal static ConversationNames? Decided(
        MessageText own,
        IReadOnlyList<MessageFacts> all,
        ItemAnalysisResponse answer,
        SanitizationRerun steps,
        PseudonymSwap swap,
        IEnumerable<OriginalOfKind> freshNames,
        IReadOnlyDictionary<OriginalOfKind, string> sharedMarkers)
    {
        if (MessageFacts.GroupsOf(own, answer, (steps, swap)) is not { } groups)
        {
            return null;
        }

        var shared = new Dictionary<OriginalOfKind, string>(sharedMarkers);
        var fresh = new Dictionary<OriginalOfKind, int>();
        foreach (var name in freshNames.Where(name => !shared.ContainsKey(name)))
        {
            if (!groups.TryGetValue(name, out var group))
            {
                return null;
            }

            var digest = ConversationMaps.Digest(name);
            var held = all.SelectMany(facts => facts.Produced).Where(mention => string.Equals(mention.Name, digest, StringComparison.Ordinal)).Select(mention => mention.Marker);
            if ((held.FirstOrDefault() ?? MarkerOf(name.Kind, group, (own.ItemId, all))) is { } marker)
            {
                shared[name] = marker;
            }
            else if (MayHold(name, all, swap.Boundaries))
            {
                return null;
            }
            else
            {
                fresh[name] = group;
            }
        }

        return new ConversationNames(shared, fresh);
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
    private static bool MayHold(OriginalOfKind name, IReadOnlyList<MessageFacts> all, ITextBoundaries boundaries)
    {
        if (all.Any(facts => facts.Unknown || facts.Orphans.Contains(name.Kind)))
        {
            return true;
        }

        var digest = MessageFacts.NameDigest(name.Original, boundaries);
        return name.Kind == MarkerKind.Person && all.Any(facts => string.Equals(facts.Author?.Name, digest, StringComparison.Ordinal));
    }
}
