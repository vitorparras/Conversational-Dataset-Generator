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
    /// <summary>The answer with the markers the conversation gives the names new to the item, or its refusal, or a try spent; none when the rerun brings back no such name.</summary>
    /// <param name="naming">What keeps the answer of the service for the conversation.</param>
    /// <param name="work">The rerun of the steps in force and the swap.</param>
    /// <param name="item">What the item holds, the recognizer at the boundary, the reading of its batch and the batch.</param>
    /// <param name="cancellationToken">Cancels the readings and the analysis.</param>
    internal static async Task<Func<RerunSource, RerunAnswer>?> AnswerAsync(
        ConversationNaming naming,
        (SanitizationRerun Steps, PseudonymSwap Swap) work,
        (RerunSource Held, Func<IRecognizer> Recognizer, BatchReading Reading, RerunBatch Layout) item,
        CancellationToken cancellationToken)
    {
        if (FreshOf(work, item.Held) is not { Count: > 0 } fresh)
        {
            return null;
        }

        var named = await naming.NamesAsync(WorkOf(work, item.Recognizer, (item.Reading, item.Layout)), OwnOf(item.Held, item.Layout), fresh, cancellationToken).ConfigureAwait(false);
        if (named.Names is { } names)
        {
            return again => RerunAnswer.Of(DecidedItemTexts.Rerun(work.Steps, work.Swap, again, names));
        }

        return named.Refused ? _ => new RerunAnswer(null, RerunRefusal.PseudonymWithoutPair) : _ => RerunAnswer.Unanswered;
    }

    /// <summary>The steps and the swap, the service asked as the submission asks it, and the items of the batch opened by the reading, each with its event.</summary>
    private static NamingWork WorkOf((SanitizationRerun Steps, PseudonymSwap Swap) work, Func<IRecognizer> recognizer, (BatchReading Reading, RerunBatch Layout) batch)
    {
        var (reading, layout) = batch;
        var opened = new MessageReading(
            [.. layout.Items.Select(other => new ConversationItem(other.ItemId, other.Emptied, other.MapId))],
            async (map, token) => (await reading.MapOf(map, token).ConfigureAwait(false))?.Select(EntryOf).ToList(),
            reading.Raw,
            async (item, token) => DecidedItemTexts.Held(await reading.Occurrences(item, token).ConfigureAwait(false)));
        return new NamingWork(
            work.Steps, work.Swap, async (texts, token) => (await recognizer().RecognizeItemAsync(SubmissionAnalysis.RequestOf(texts), token).ConfigureAwait(false)).Response, opened);
    }

    /// <summary>The item as it was read, at its position in its batch, with its occurrences as the steps read them and the entries of its map.</summary>
    private static MessageText OwnOf(RerunSource held, RerunBatch layout)
    {
        var position = layout.Items.Select((other, at) => (other.ItemId, At: at)).First(other => other.ItemId == held.ItemId).At;
        return new(held.ItemId, position, held.Raw, DecidedItemTexts.Held(held), [.. held.Map!.Select(EntryOf)]);
    }

    /// <summary>An entry of a map, with the kind of its marker.</summary>
    private static MessageEntry EntryOf(NewMapEntry entry) => new(entry.Marker, RerunSwapping.MarkerOf(entry.Marker).Kind, entry.Original, entry.Author);

    /// <summary>The names the rerun of the item brings back with no pair of the same original and kind in its map, each once; none when the text does not change.</summary>
    private static List<OriginalOfKind> FreshOf((SanitizationRerun Steps, PseudonymSwap Swap) work, RerunSource held)
    {
        var produced = work.Steps.Rerun(held.Raw, DecidedItemTexts.Held(held), held.StoredText);
        if (produced.Identical || produced.Result.Sanitized is not { } sanitized)
        {
            return [];
        }

        var known = held.Map!.Select(entry => new OriginalOfKind(entry.Original, RerunSwapping.MarkerOf(entry.Marker).Kind)).ToHashSet();
        return [.. sanitized.Pseudonyms.Select(pseudonym => new OriginalOfKind(work.Swap.Original(sanitized.Text, pseudonym.Occurrence), MarkerKinds.Of(pseudonym.Occurrence.Kind)!.Value))
            .Distinct().Where(name => !known.Contains(name))];
    }
}
