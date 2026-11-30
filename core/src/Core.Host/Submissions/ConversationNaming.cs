using Core.Boundary.Contracts;
using Core.Ingestion.Pseudonymizing;
using Core.Ingestion.Sanitizing;
using Core.Persistence.Content.Rerun;

namespace Core.Host.Submissions;

/// <summary>The rerun of the steps in force and the swap, the recognizer at the boundary and what opens the other messages of the conversation.</summary>
internal sealed record NamingWork(SanitizationRerun Steps, PseudonymSwap Swap, Func<IRecognizer> Recognizer, BatchReading Reading);

/// <summary>
/// The markers a message of a conversation rerun takes for the names new to it (issue 958), by the same rule as the submission (decision 0060). The maps of the other messages open in the
/// order they came in until each name has a pair of the same original and kind. A name left with none is grouped again by the service with the texts of the conversation: it takes the
/// marker its message holds in the group, the author's, or that of the first message of the group, of the same kind; or one new marker for the group, refused when a message of the
/// conversation may hold the person under another spelling. A conversation that lost a message is not grouped again. What is kept holds no text: digests, markers and groups.
/// </summary>
internal sealed class ConversationNaming
{
    private static readonly RerunAnswer Refused = new(null, RerunRefusal.PseudonymWithoutPair);

    private readonly ConversationMaps maps = new();

    private readonly Dictionary<string, Conversation> conversations = new(StringComparer.Ordinal);

    /// <summary>The markers of the names new to the item; or the answer when it is refused or the service or a reading did not answer.</summary>
    /// <param name="work">The rerun, the swap, the recognizer and the reading.</param>
    /// <param name="item">The item, as it was read, and its batch.</param>
    /// <param name="fresh">The names new to the item, by their original and kind, each once.</param>
    /// <param name="cancellationToken">Cancels the readings and the analysis.</param>
    internal async Task<(ConversationNames? Names, RerunAnswer? Settled)> NamesAsync(
        NamingWork work, (RerunSource Held, RerunBatch Layout) item, IReadOnlyList<(string Original, MarkerKind Kind)> fresh, CancellationToken cancellationToken)
    {
        if (await maps.FoundAsync(work.Reading, (item.Held.ItemId, item.Layout), fresh, cancellationToken).ConfigureAwait(false) is not { } found)
        {
            return (null, RerunAnswer.Unanswered);
        }

        if (found.Complete)
        {
            return (new ConversationNames(found.Shared, new Dictionary<(string, MarkerKind), int>()), null);
        }

        return item.Layout.Items.Any(other => other.Emptied) ? (null, Refused) : await GroupedAsync(work, item, found, cancellationToken).ConfigureAwait(false);
    }

    private async Task<(ConversationNames?, RerunAnswer?)> GroupedAsync(NamingWork work, (RerunSource Held, RerunBatch Layout) item, FoundNames found, CancellationToken cancellationToken)
    {
        var (held, layout) = item;
        var conversation = ConversationOf(layout);
        var placed = layout.Items.Select((other, position) => (Item: other, Position: position)).ToList();
        var messages = new Dictionary<long, MessageText>();
        foreach (var other in placed.Where(other => other.Item.ItemId != held.ItemId && !conversation.Holds(other.Item)))
        {
            if (await MessageAsync(work.Reading, other, found, cancellationToken).ConfigureAwait(false) is not { } message)
            {
                return (null, RerunAnswer.Unanswered);
            }

            messages[other.Item.ItemId] = message;
        }

        var own = new MessageText(held.ItemId, placed.First(other => other.Item.ItemId == held.ItemId).Position, held.Raw, held.Occurrences, held.Map!);
        messages[held.ItemId] = own;
        if (conversation.Answer is null && !await AskedAsync(work.Recognizer, conversation, layout.Items.Select(other => messages[other.ItemId]), cancellationToken).ConfigureAwait(false))
        {
            return (null, RerunAnswer.Unanswered);
        }

        var answer = conversation.Answer!;
        foreach (var message in messages.Values.Where(message => message.ItemId != held.ItemId))
        {
            conversation.Facts[(message.ItemId, layout.Items.First(other => other.ItemId == message.ItemId).MapId)] = MessageFacts.Of(message, answer, (work.Steps, work.Swap));
        }

        var all = layout.Items.Select(other => other.ItemId == held.ItemId ? MessageFacts.Of(own, answer, (work.Steps, work.Swap)) : conversation.Facts[(other.ItemId, other.MapId)]);
        return ConversationDecision.Decided((own, [.. all]), answer, work.Swap, (found.Fresh, found.Shared));
    }

    /// <summary>Asks the service for the texts of the conversation, each with its author, and keeps the answer; false when it did not answer, which is asked again the next time.</summary>
    private static async Task<bool> AskedAsync(Func<IRecognizer> recognizer, Conversation conversation, IEnumerable<MessageText> messages, CancellationToken cancellationToken)
    {
        var request = SubmissionAnalysis.RequestOf([.. messages.Select(message => new ItemText(message.Raw, message.Author))]);
        if ((await recognizer().RecognizeItemAsync(request, cancellationToken).ConfigureAwait(false)).Response is not { } response)
        {
            return false;
        }

        conversation.Answer = response;
        conversation.Facts.Clear();
        return true;
    }

    /// <summary>The other message opened: its map, opened already when it was, its raw text and its occurrences; none when the map or the text did not open.</summary>
    private static async Task<MessageText?> MessageAsync(BatchReading reading, (RerunBatchItem Item, int Position) other, FoundNames found, CancellationToken cancellationToken)
    {
        var (item, position) = other;
        var entries = await found.EntriesAsync(reading, item.MapId, cancellationToken).ConfigureAwait(false);
        if (entries is null || await reading.Raw(item.ItemId, cancellationToken).ConfigureAwait(false) is not { } raw)
        {
            return null;
        }

        return new MessageText(item.ItemId, position, raw, await reading.Occurrences(item.ItemId, cancellationToken).ConfigureAwait(false), entries);
    }

    /// <summary>What is kept of the conversation of the items given, in the order they came in.</summary>
    private Conversation ConversationOf(RerunBatch layout)
    {
        var key = string.Join(',', layout.Items.Select(other => other.ItemId));
        if (!conversations.TryGetValue(key, out var conversation))
        {
            if (conversations.Count >= RerunAnswers.Remembered)
            {
                conversations.Clear();
            }

            conversations[key] = conversation = new Conversation();
        }

        return conversation;
    }

    /// <summary>The answer of the service for a conversation, and what each of its messages holds, by its item and map.</summary>
    private sealed class Conversation
    {
        internal ItemAnalysisResponse? Answer { get; set; }

        internal Dictionary<(long ItemId, long? MapId), MessageFacts> Facts { get; } = [];

        /// <summary>Whether the answer kept holds the message as it is now, with the same map.</summary>
        internal bool Holds(RerunBatchItem item) => Answer is not null && Facts.ContainsKey((item.ItemId, item.MapId));
    }
}
