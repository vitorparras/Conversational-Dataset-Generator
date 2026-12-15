namespace Core.Persistence.Ingestion;

/// <summary>An item as the list of the stock shows it: no word of its material.</summary>
/// <param name="Id">The item.</param>
/// <param name="Batch">The batch it came in with.</param>
/// <param name="Entrance">When it came in.</param>
/// <param name="Form">The form it holds (the one it was accommodated into, or else the one its batch declared); null when the batch declared none.</param>
/// <param name="Condition">Its condition.</param>
public sealed record CollectionEntry(long Id, long Batch, DateTimeOffset Entrance, string? Form, CollectionCondition Condition)
{
    /// <summary>How far its annotation is; null when the reading did not ask.</summary>
    public CollectionAnnotation? Annotation { get; init; }
}
