using Core.Boundary.Contracts;
using Core.Ingestion.Pseudonymizing;
using Core.Ingestion.Sanitizing;
using Core.Persistence.Content.Rerun;
using Core.Persistence.Content.Writing;

namespace Core.Host.Submissions;

/// <summary>
/// The answer of the rerun for an item of a batch kept as one conversation whose rerun brings back names its map does not hold (issue 958): the host reads the batch and asks the
/// service, and the naming of Core.Ingestion decides the markers.
/// </summary>
internal static class RerunNaming
{
    /// <summary>
    /// The answer with the markers the conversation gives the names new to the item, as before when the rerun brings back no such name, or its refusal, or a try spent. The steps in
    /// force run once on what the item holds, and the answer takes what they made while the item it is given holds the same.
    /// </summary>
    /// <param name="naming">What keeps the answer of the service for the conversation.</param>
    /// <param name="work">The rerun of the steps in force and the swap.</param>
    /// <param name="held">What the item holds.</param>
    /// <param name="recognizer">The recognizer at the boundary.</param>
    /// <param name="reading">The reading of its batch.</param>
    /// <param name="layout">The batch.</param>
    /// <param name="cancellationToken">Cancels the readings and the analysis.</param>
    internal static async Task<Func<RerunSource, RerunAnswer>> AnswerAsync(
        ConversationNaming naming,
        (SanitizationRerun Steps, PseudonymSwap Swap) work,
        RerunSource held,
        Func<IRecognizer> recognizer,
        BatchReading reading,
        RerunBatch layout,
        CancellationToken cancellationToken)
    {
        var produced = ProducedOf(work.Steps, held);
        RerunText StepsOf(RerunSource again) => Same(again, held) ? produced : ProducedOf(work.Steps, again);
        if (FreshOf(work.Swap, held, produced) is not { Count: > 0 } fresh)
        {
            return again => RerunAnswer.Of(DecidedItemTexts.Rerun(work.Swap, again, StepsOf(again), null));
        }

        var named = await naming.NamesAsync(
            WorkOf(work.Steps, work.Swap, recognizer, reading, layout), OwnOf(held, layout), fresh, cancellationToken).ConfigureAwait(false);
        if (named.Names is { } names)
        {
            return again => RerunAnswer.Of(Recognized(DecidedItemTexts.Rerun(work.Swap, again, StepsOf(again), names), named));
        }

        return named.Refused ? _ => new RerunAnswer(null, RerunRefusal.PseudonymWithoutPair) : _ => RerunAnswer.Unanswered;
    }

    /// <summary>What the rerun produced, with the versions of the recognizer of the analysis the names were grouped by; as it is when the maps named them, with no analysis.</summary>
    internal static Resanitized? Recognized(Resanitized? produced, NamingOutcome named) =>
        produced is null ? null : produced with { ModelVersion = named.ModelVersion, ContractVersion = named.ContractVersion };

    /// <summary>What the steps in force make of what the item holds.</summary>
    private static RerunText ProducedOf(SanitizationRerun steps, RerunSource held) => steps.Rerun(held.Raw, DecidedItemTexts.Held(held), held.StoredText);

    /// <summary>Whether the item given holds the raw text, the occurrences and the stored text the steps ran on.</summary>
    private static bool Same(RerunSource again, RerunSource held) =>
        string.Equals(again.Raw, held.Raw, StringComparison.Ordinal)
        && ReferenceEquals(again.Occurrences, held.Occurrences)
        && string.Equals(again.StoredText, held.StoredText, StringComparison.Ordinal);

    /// <summary>The steps and the swap, the service asked as the submission asks it, and the items of the batch opened by the reading, each with its event.</summary>
    private static NamingWork WorkOf(SanitizationRerun steps, PseudonymSwap swap, Func<IRecognizer> recognizer, BatchReading reading, RerunBatch layout)
    {
        var opened = new MessageReading(
            [.. layout.Items.Select(other => new ConversationItem(other.ItemId, other.Emptied, other.MapId))],
            async (map, token) => (await reading.MapOf(map, token).ConfigureAwait(false))?.Select(EntryOf).ToList(),
            reading.Raw,
            async (item, token) => DecidedItemTexts.Held(await reading.Occurrences(item, token).ConfigureAwait(false)));
        return new NamingWork(
            steps, swap, async (texts, token) => (await recognizer().RecognizeItemAsync(SubmissionAnalysis.RequestOf(texts), token).ConfigureAwait(false)).Response, opened);
    }

    /// <summary>The item as it was read, at its position in its batch, with its occurrences as the steps read them and the entries of its map.</summary>
    private static MessageText OwnOf(RerunSource held, RerunBatch layout)
    {
        var position = layout.Items.Select((other, at) => (other.ItemId, At: at)).First(other => other.ItemId == held.ItemId).At;
        return new(held.ItemId, position, held.Raw, DecidedItemTexts.Held(held), [.. held.Map!.Select(EntryOf)]);
    }

    /// <summary>An entry of a map, with the kind of its marker.</summary>
    private static MessageEntry EntryOf(NewMapEntry entry) => new(entry.Marker, RerunSwapping.MarkerOf(entry.Marker).Kind, entry.Original, entry.Author);

    /// <summary>
    /// The names the rerun of the item brings back with no pair of the same original and kind in its map, each once, but for a name the map holds by its text in the raw one, as it holds
    /// a name no step changed; none when the text does not change.
    /// </summary>
    private static List<OriginalOfKind> FreshOf(PseudonymSwap swap, RerunSource held, RerunText produced)
    {
        if (produced.Identical || produced.Result.Sanitized is not { } sanitized)
        {
            return [];
        }

        var known = held.Map!.Select(entry => new OriginalOfKind(entry.Original, RerunSwapping.MarkerOf(entry.Marker).Kind)).ToHashSet();
        OriginalOfKind Name(string text, Occurrence occurrence, string kind) => new(swap.Original(text, occurrence), MarkerKinds.Of(kind)!.Value);
        return [.. sanitized.Pseudonyms.Zip(sanitized.Sources).Where(pair => !known.Contains(Name(held.Raw, pair.Second, pair.First.Occurrence.Kind)))
            .Select(pair => Name(sanitized.Text, pair.First.Occurrence, pair.First.Occurrence.Kind)).Distinct().Where(name => !known.Contains(name))];
    }
}
