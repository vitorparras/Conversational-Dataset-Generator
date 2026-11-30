namespace Core.Persistence.Content.Rerun;

/// <summary>The batch of an item rerun, as the rerun reads it with the item: whether it is a conversation, and its items in the order they came in; no text.</summary>
/// <param name="Conversation">Whether the batch was declared a conversation, whose messages share the markers of one person.</param>
/// <param name="Items">The items of the batch, emptied ones among them.</param>
public sealed record RerunBatch(bool Conversation, IReadOnlyList<RerunBatchItem> Items)
{
    /// <summary>Whether the batch read again is laid out as this one: the same items, emptied the same, each with the same map.</summary>
    internal bool Same(RerunBatch again) => Conversation == again.Conversation && Items.SequenceEqual(again.Items);

    /// <summary>The form and how many items; never an id.</summary>
    public override string ToString() => $"RerunBatch {{ Conversation = {Conversation}, Items = {Items.Count} }}";
}
