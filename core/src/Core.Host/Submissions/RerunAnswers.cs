using Core.Boundary.Contracts;
using Core.Ingestion.Deciding;
using Core.Ingestion.Pseudonymizing;
using Core.Ingestion.Sanitizing;
using Core.Persistence.Content.Rerun;
using Core.Persistence.Content.Writing;

namespace Core.Host.Submissions;

/// <summary>
/// The answer of the rerun for a held item (issue 102, F3). An item stored before the coreference gets its first pseudonymized text: the service gives only the groups of the raw text,
/// asked with the texts of its batch and with no author, which the item does not keep, so that the batch improves the groups within its message alone. The service is asked once for a
/// batch, before the transaction of the item, and its answer serves every item of the batch while its items stay the same. An occurrence held with no pair in the answer refuses the item
/// with the reason, and a service that does not answer spends a try of it. A message of a conversation whose rerun brings back names its map does not hold takes for them the markers
/// the conversation gives (issue 958). Every other item is rerun as before.
/// </summary>
internal sealed class RerunAnswers
{
    /// <summary>How many batches the answers are kept for before they are let go.</summary>
    internal const int Remembered = 16;

    private readonly Dictionary<string, IReadOnlyList<GroupedOccurrence>> asked = new(StringComparer.Ordinal);

    private readonly ConversationNaming naming = new();

    private readonly Func<RerunSource, BatchReading?> readingOf;

    /// <summary>The answers that open the other items with the reading the item was read with.</summary>
    internal RerunAnswers()
        : this(BatchReading.Of)
    {
    }

    /// <summary>The answers that open the other items as the function given does.</summary>
    /// <param name="readingOf">What opens the other items of the batch of an item, each with its event; none when its batch was not read.</param>
    internal RerunAnswers(Func<RerunSource, BatchReading?> readingOf)
    {
        this.readingOf = readingOf;
    }

    /// <summary>The answer for the item, asking the service only for an item stored before the coreference or a message with names new to it.</summary>
    /// <param name="work">The rerun of the steps in force and the swap.</param>
    /// <param name="recognizer">The recognizer at the boundary, asked only for such an item.</param>
    /// <param name="held">What the item holds, with its batch.</param>
    /// <param name="cancellationToken">Cancels the analysis.</param>
    internal static async Task<RerunAnswer> OfAsync((SanitizationRerun Steps, PseudonymSwap Swap) work, Func<IRecognizer> recognizer, RerunSource held, CancellationToken cancellationToken) =>
        (await new RerunAnswers().PreparedAsync(work, recognizer, held, cancellationToken).ConfigureAwait(false))(held);

    /// <summary>The answer for the item as it is read again in the transaction, prepared before it: the service is asked and the other items opened here, and never by the answer.</summary>
    /// <param name="work">The rerun of the steps in force and the swap.</param>
    /// <param name="recognizer">The recognizer at the boundary, asked only for such an item.</param>
    /// <param name="held">What the item holds, with its batch.</param>
    /// <param name="cancellationToken">Cancels the readings and the analysis.</param>
    internal Task<Func<RerunSource, RerunAnswer>> PreparedAsync(
        (SanitizationRerun Steps, PseudonymSwap Swap) work, Func<IRecognizer> recognizer, RerunSource held, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(recognizer);
        ArgumentNullException.ThrowIfNull(held);
        return PreparingAsync(work, recognizer, held, cancellationToken);
    }

    private async Task<Func<RerunSource, RerunAnswer>> PreparingAsync(
        (SanitizationRerun Steps, PseudonymSwap Swap) work, Func<IRecognizer> recognizer, RerunSource held, CancellationToken cancellationToken)
    {
        RerunAnswer AsBefore(RerunSource again) => RerunAnswer.Of(DecidedItemTexts.Rerun(work.Steps, work.Swap, again));
        var reading = readingOf(held);
        if (held.Layout is not { } layout)
        {
            return AsBefore;
        }

        if (held.Map is null)
        {
            return DecidedItemTexts.Held(held) is { } stored ? await FirstAsync(work, (recognizer, reading), (held, stored), cancellationToken).ConfigureAwait(false) : AsBefore;
        }

        if (!layout.Conversation || reading is null || FreshOf(work, held) is not { Count: > 0 } fresh)
        {
            return AsBefore;
        }

        var named = await naming.NamesAsync(WorkOf(work, recognizer, (reading, layout)), OwnOf(held, layout), fresh, cancellationToken).ConfigureAwait(false);
        return named.Names is { } names
            ? again => RerunAnswer.Of(DecidedItemTexts.Rerun(work.Steps, work.Swap, again, names))
            : named.Refused ? _ => new RerunAnswer(null, RerunRefusal.PseudonymWithoutPair) : _ => RerunAnswer.Unanswered;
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

    /// <summary>The first pseudonymized text of an item stored before the coreference, with the groups of its text among the items of its batch not emptied.</summary>
    private async Task<Func<RerunSource, RerunAnswer>> FirstAsync(
        (SanitizationRerun Steps, PseudonymSwap Swap) work,
        (Func<IRecognizer> Recognizer, BatchReading? Reading) ask,
        (RerunSource Held, IReadOnlyList<DecidedOccurrence> Stored) item,
        CancellationToken cancellationToken)
    {
        var position = Kept(item.Held).IndexOf(item.Held.ItemId);
        if (await GroupsAsync(ask, item.Held, cancellationToken).ConfigureAwait(false) is not { } groups)
        {
            return _ => RerunAnswer.Unanswered;
        }

        return again => OccurrencePairing.Paired(item.Stored, groups, position) is { } paired
            ? RerunAnswer.Of(DecidedItemTexts.First(work.Steps, work.Swap, again, paired))
            : new RerunAnswer(null, RerunRefusal.PseudonymWithoutPair);
    }

    /// <summary>The items of the batch of the item not emptied, in the order they came in.</summary>
    private static List<long> Kept(RerunSource held) => [.. held.Layout!.Items.Where(other => !other.Emptied).Select(other => other.ItemId)];

    /// <summary>
    /// The groups the service gave for the raw texts of the items, the item's own as it holds it and the others opened, asked now when it was not asked for the same items; none when a
    /// text did not open or the service did not answer, which is asked again the next time.
    /// </summary>
    private async Task<IReadOnlyList<GroupedOccurrence>?> GroupsAsync(
        (Func<IRecognizer> Recognizer, BatchReading? Reading) ask, RerunSource held, CancellationToken cancellationToken)
    {
        var kept = Kept(held);
        var key = string.Join(',', kept);
        if (asked.TryGetValue(key, out var known))
        {
            return known;
        }

        var texts = new List<ItemText>(kept.Count);
        foreach (var itemId in kept)
        {
            var raw = itemId == held.ItemId ? held.Raw : await RawAsync(ask.Reading, itemId, cancellationToken).ConfigureAwait(false);
            if (raw is null)
            {
                return null;
            }

            texts.Add(new ItemText(raw, null));
        }

        if ((await ask.Recognizer().RecognizeItemAsync(SubmissionAnalysis.RequestOf(texts), cancellationToken).ConfigureAwait(false)).Response is not { } response)
        {
            return null;
        }

        if (asked.Count >= Remembered)
        {
            asked.Clear();
        }

        asked[key] = response.Occurrences;
        return response.Occurrences;
    }

    /// <summary>The raw text of another item of the batch, opened with its event; none when there is no reading or it did not open.</summary>
    private static async Task<string?> RawAsync(BatchReading? reading, long itemId, CancellationToken cancellationToken) =>
        reading is null ? null : await reading.Raw(itemId, cancellationToken).ConfigureAwait(false);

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
