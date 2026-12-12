using Core.Boundary.Contracts;
using Core.Ingestion.Deciding;
using Core.Ingestion.Pseudonymizing;
using Core.Ingestion.Sanitizing;
using Core.Persistence.Content;
using Core.Persistence.Content.Rerun;
using Core.Persistence.Content.Writing;

namespace Core.Host.Submissions;

/// <summary>
/// The one place where the texts of an item are built for the writer: from the material the destinations were decided for, and from nothing else. The writer stores what it is given and
/// decides nothing, and the constructors of what it stores are the host's alone, so that no item is recorded as clean by a caller that did not analyse its text (issue 84, CA-1). The rerun
/// builds them again from the raw text and the destinations decided when the item came in, which are not decided again (issue 97).
/// </summary>
internal static class DecidedItemTexts
{
    /// <summary>The texts of the item that is the text of the material at the position given, with what the sanitization left of it.</summary>
    /// <param name="material">The material with the destination decided for every occurrence of every text.</param>
    /// <param name="text">The position of the text in the material.</param>
    /// <param name="raw">The text as it arrived.</param>
    /// <param name="clean">The sanitized text, its trail and the report of each step.</param>
    internal static NewItemText Of(DecidedMaterial material, int text, string raw, SanitizedText clean)
    {
        ArgumentNullException.ThrowIfNull(material);
        ArgumentNullException.ThrowIfNull(clean);
        var stored = material.Of(text).Select(Stored).ToList();
        return new NewItemText(raw, null, stored) { Sanitization = Stored(clean), ModelVersion = material.ModelVersion, ContractVersion = material.ContractVersion };
    }

    /// <summary>The texts of the item as <see cref="Of"/> gives them, with the text the swap made of the sanitized one and an entry of the map for each marker and original it holds.</summary>
    /// <param name="material">The material with the destination decided for every occurrence of every text.</param>
    /// <param name="text">The position of the text in the material.</param>
    /// <param name="raw">The text as it arrived.</param>
    /// <param name="clean">The sanitized text.</param>
    /// <param name="swap">What the swap made of it.</param>
    internal static NewItemText Swapped(DecidedMaterial material, int text, string raw, SanitizedText clean, Pseudonymized swap)
    {
        ArgumentNullException.ThrowIfNull(swap);
        var plain = Of(material, text, raw, clean);
        return new NewItemText(raw, swap.Text, plain.Occurrences!)
        {
            Sanitization = plain.Sanitization,
            Map = [.. swap.Entries.Select(Written)],
            ModelVersion = plain.ModelVersion,
            ContractVersion = plain.ContractVersion,
        };
    }

    /// <summary>
    /// What the rerun of the steps in force makes of what the item holds, or none when the rerun refused an item whose destinations were never decided; the occurrences held keep no
    /// part of speech nor role, which no step reads. An item pseudonymized whose sanitized text changes is pseudonymized again by the swap, with the markers of its map and of the names
    /// the conversation gives, when given (issue 958).
    /// </summary>
    internal static Resanitized? Rerun(SanitizationRerun steps, PseudonymSwap swap, RerunSource held, ConversationNames? names = null) =>
        Rerun(swap, held, steps.Rerun(held.Raw, Held(held), held.StoredText), names);

    /// <summary>What the rerun makes of what the item holds, given what the steps in force made of it, so that they do not run twice on the same item.</summary>
    internal static Resanitized? Rerun(PseudonymSwap swap, RerunSource held, RerunText produced, ConversationNames? names)
    {
        if (produced.Result.Sanitized is not { } sanitized)
        {
            return null;
        }

        var resanitized = Produced(sanitized, produced.Identical);
        if (held.Map is null || produced.Identical)
        {
            return resanitized;
        }

        var (text, map, shared) = RerunSwapping.Again(swap, held, sanitized, names ?? ConversationNames.None);
        return resanitized with { Pseudonymized = text, Map = map, Shared = shared.Count == 0 ? null : shared };
    }

    /// <summary>
    /// What the rerun makes of an item stored before the coreference, with its first pseudonymized text and map: the occurrences it holds, each with the group of its pair, keep their
    /// destinations, but for the place a slice before A preserved, which becomes a marker (decision 0056). No mention refers to an author, whom the item does not keep, and the draw is
    /// the item's own, without the markers another item holds.
    /// </summary>
    internal static Resanitized? First(SanitizationRerun steps, PseudonymSwap swap, RerunSource held, IEnumerable<DecidedOccurrence> paired)
    {
        var produced = steps.Rerun(held.Raw, [.. paired.Select(Placed)], held.StoredText);
        if (produced.Result.Sanitized is not { } sanitized)
        {
            return null;
        }

        var request = new SwapRequest { Sanitized = sanitized.Text, Occurrences = [.. sanitized.Pseudonyms.Select(mention => MentionReferents.Refer(mention, []))], ItemId = held.ItemId };
        var swapped = swap.Swap(request, marker => held.Taken.Contains(marker.Text));
        return Produced(sanitized, produced.Identical) with { Pseudonymized = swapped.Text, Map = [.. swapped.Entries.Select(Written)] };
    }

    /// <summary>What the rerun produced, with the versions of the recognizer of the new analysis it asked, under the contract every analysis is asked under.</summary>
    internal static Resanitized? Analysed(Resanitized? produced, string? model) =>
        produced is null ? null : produced with { ModelVersion = DecidedMaterial.Kept(model), ContractVersion = ContractVersion.Current };

    /// <summary>The occurrences the item holds, as the steps read them, with no part of speech nor role.</summary>
    internal static List<DecidedOccurrence>? Held(RerunSource source) => Held(source.Occurrences);

    /// <summary>The occurrences given, as the steps read them, with no part of speech nor role.</summary>
    internal static List<DecidedOccurrence>? Held(IReadOnlyList<ItemOccurrence>? occurrences) =>
        occurrences?.Select(occurrence => new DecidedOccurrence(new Occurrence(occurrence.Start, occurrence.End, occurrence.Kind, "", ""), Decided(occurrence.Destination))).ToList();

    private static DecidedOccurrence Placed(DecidedOccurrence held) =>
        held.Destination == Destination.Preserve && string.Equals(held.Occurrence.Kind, OccurrenceKinds.Location, StringComparison.Ordinal)
            ? held with { Destination = Destination.Pseudonymize }
            : held;

    private static NewMapEntry Written(MapEntry entry) => new(entry.Marker.Text, entry.Original, entry.IsAuthor, OccurrenceDestination.Pseudonymize);

    private static Resanitized Produced(SanitizedText clean, bool identical)
    {
        var stored = Stored(clean);
        return new Resanitized(stored.Text, stored.Version, stored.Steps, stored.Trail, stored.Counts, stored.Untreated, identical);
    }

    private static ItemSanitization Stored(SanitizedText clean) => new()
    {
        Text = clean.Text,
        Version = clean.Version,
        Steps = string.Join("\n", clean.Order.Select(step => $"{step.Name}@{step.Version}")),
        Trail = TrailJson.Write(clean.Trail),
        Counts = [.. clean.Report.Select(step => step.Count)],
        Untreated = [.. clean.Report.Select(step => step.Untreated)],
    };

    private static ItemOccurrence Stored(DecidedOccurrence decided) =>
        new(decided.Occurrence.Start, decided.Occurrence.End, decided.Occurrence.Kind, Stored(decided.Destination));

    private static OccurrenceDestination Stored(Destination destination) => destination switch
    {
        Destination.Remove => OccurrenceDestination.Remove,
        Destination.Pseudonymize => OccurrenceDestination.Pseudonymize,
        Destination.Preserve => OccurrenceDestination.Preserve,
        _ => throw new ArgumentOutOfRangeException(nameof(destination), destination, "The destination is not one of the three."),
    };

    private static Destination Decided(OccurrenceDestination destination) => destination switch
    {
        OccurrenceDestination.Remove => Destination.Remove,
        OccurrenceDestination.Pseudonymize => Destination.Pseudonymize,
        OccurrenceDestination.Preserve => Destination.Preserve,
        _ => throw new ArgumentOutOfRangeException(nameof(destination), destination, "The destination is not one of the three."),
    };
}
