namespace Core.Persistence.Content.Rerun;

/// <summary>An item of the batch of an item rerun.</summary>
/// <param name="ItemId">The item.</param>
/// <param name="Emptied">Whether it was emptied.</param>
/// <param name="MapId">The map it holds not emptied; none when it holds none.</param>
public sealed record RerunBatchItem(long ItemId, bool Emptied, long? MapId);
