using Core.Boundary.Contracts;
using Core.Ingestion.Deciding;

namespace Core.Ingestion.Pseudonymizing;

/// <summary>
/// The markers a message of a conversation rerun takes for the names new to it (issue 958), by the same rule as the submission (decision 0060). The maps of the other messages open in the
/// order they came in until each name has a pair of the same original and kind. A name left with none is grouped again by the service with the texts of the conversation: it takes the
/// marker its message holds in the group, the author's, or that of the first message of the group, of the same kind; or one new marker for the group, refused when a message of the
/// conversation may hold the person under another spelling. A conversation that lost a message is not grouped again. What is kept holds no text: digests, markers and groups.
/// </summary>
public sealed class ConversationNaming
{
    /// <summary>How many conversations are kept before they are let go.</summary>
    private const int Remembered = 16;

    private readonly ConversationMaps maps = new();

    private readonly Dictionary<string, Conversation> conversations = new(StringComparer.Ordinal);

    /// <summary>The markers of the names new to the message; or the refusal; or neither when the service or a reading did not answer.</summary>
    /// <param name="work">The rerun, the swap, what asks the service and the reading.</param>
    /// <param name="own">The message rerun, as it was read, at its position in the conversation.</param>
    /// <param name="fresh">The names new to the message, by their original and kind, each once.</param>
    /// <param name="cancellationToken">Cancels the readings and the analysis.</param>
    public Task<NamingOutcome> NamesAsync(NamingWork work, MessageText own, IReadOnlyList<OriginalOfKind> fresh, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        ArgumentNullException.ThrowIfNull(own);
        ArgumentNullException.ThrowIfNull(fresh);
        return NamingAsync(work, own, fresh, cancellationToken);
    }

    private async Task<NamingOutcome> NamingAsync(NamingWork work, MessageText own, IReadOnlyList<OriginalOfKind> fresh, CancellationToken cancellationToken)
    {
        if (await maps.FoundAsync(work.Reading, own.ItemId, fresh, cancellationToken).ConfigureAwait(false) is not { } found)
        {
            return NamingOutcome.Unanswered;
        }

        if (found.Complete)
        {
            return new NamingOutcome(new ConversationNames(found.Shared, new Dictionary<OriginalOfKind, int>()), false);
        }

        return work.Reading.Items.Any(other => other.Emptied) ? NamingOutcome.Refusal : await GroupedAsync(work, own, found, cancellationToken).ConfigureAwait(false);
    }

    private async Task<NamingOutcome> GroupedAsync(NamingWork work, MessageText own, FoundNames found, CancellationToken cancellationToken)
    {
        var items = work.Reading.Items;
        var conversation = ConversationOf(items);
        var placed = items.Select((other, position) => (Item: other, Position: position)).ToList();
        var messages = new Dictionary<long, MessageText>();
        foreach (var (item, position) in placed.Where(other => other.Item.ItemId != own.ItemId && !conversation.Holds(other.Item)))
        {
            if (await MessageAsync(work.Reading, item, position, found, cancellationToken).ConfigureAwait(false) is not { } message)
            {
                return NamingOutcome.Unanswered;
            }

            messages[item.ItemId] = message;
        }

        messages[own.ItemId] = own;
        if (conversation.Answer is null && !await AskedAsync(work.Ask, conversation, items.Select(other => messages[other.ItemId]), cancellationToken).ConfigureAwait(false))
        {
            return NamingOutcome.Unanswered;
        }

        var answer = conversation.Answer!;
        foreach (var message in messages.Values.Where(message => message.ItemId != own.ItemId))
        {
            conversation.Facts[(message.ItemId, items.First(other => other.ItemId == message.ItemId).MapId)] = MessageFacts.Of(message, answer, (work.Steps, work.Swap));
        }

        var all = items.Select(other => other.ItemId == own.ItemId ? MessageFacts.Of(own, answer, (work.Steps, work.Swap)) : conversation.Facts[(other.ItemId, other.MapId)]);
        return ConversationDecision.Decided(own, [.. all], answer, work.Steps, work.Swap, found.Fresh, found.Shared) is { } names
            ? new NamingOutcome(names, false) { ModelVersion = DecidedMaterial.Kept(answer.ModelVersion), ContractVersion = ContractVersion.Current }
            : NamingOutcome.Refusal;
    }

    /// <summary>Asks the service for the texts of the conversation, each with its author, and keeps the answer; false when it did not answer, which is asked again the next time.</summary>
    private static async Task<bool> AskedAsync(
        Func<IReadOnlyList<ItemText>, CancellationToken, Task<ItemAnalysisResponse?>> ask, Conversation conversation, IEnumerable<MessageText> messages, CancellationToken cancellationToken)
    {
        if (await ask([.. messages.Select(message => new ItemText(message.Raw, message.Author))], cancellationToken).ConfigureAwait(false) is not { } response)
        {
            return false;
        }

        conversation.Answer = response;
        conversation.Facts.Clear();
        return true;
    }

    /// <summary>The other message opened: its map, opened already when it was, its raw text and its occurrences; none when the map or the text did not open.</summary>
    private static async Task<MessageText?> MessageAsync(MessageReading reading, ConversationItem item, int position, FoundNames found, CancellationToken cancellationToken)
    {
        var entries = await found.EntriesAsync(reading, item.MapId, cancellationToken).ConfigureAwait(false);
        if (entries is null || await reading.Raw(item.ItemId, cancellationToken).ConfigureAwait(false) is not { } raw)
        {
            return null;
        }

        return new MessageText(item.ItemId, position, raw, await reading.Occurrences(item.ItemId, cancellationToken).ConfigureAwait(false), entries);
    }

    /// <summary>What is kept of the conversation of the items given, in the order they came in.</summary>
    private Conversation ConversationOf(IEnumerable<ConversationItem> items)
    {
        var key = string.Join(',', items.Select(other => other.ItemId));
        if (!conversations.TryGetValue(key, out var conversation))
        {
            if (conversations.Count >= Remembered)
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
        internal bool Holds(ConversationItem item) => Answer is not null && Facts.ContainsKey((item.ItemId, item.MapId));
    }
}
