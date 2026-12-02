using Core.Persistence.Content.Writing;

namespace Core.Persistence.Content.Rerun;

/// <summary>What the rerun of an item works from: the raw text, the occurrences decided when it came in, and the sanitized text and version it holds, if any.</summary>
/// <param name="Raw">The raw text.</param>
/// <param name="Occurrences">The occurrences and their destinations; null when the destinations were never decided.</param>
/// <param name="StoredText">The sanitized text held, cleared or not: only compared, never shown nor sent.</param>
/// <param name="StoredVersion">Its version.</param>
public sealed record RerunSource(string Raw, IReadOnlyList<ItemOccurrence>? Occurrences, string? StoredText, string? StoredVersion)
{
    /// <summary>The item rerun.</summary>
    public long ItemId { get; init; }

    /// <summary>The entries of the map the item holds, opened; null when the item is not pseudonymized.</summary>
    public IReadOnlyList<NewMapEntry>? Map { get; init; }

    /// <summary>The markers another batch holds, met by the draws before this one; a marker new to the item is none of them.</summary>
    public IReadOnlySet<string> Taken { get; init; } = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>The batch of the item as it was read with it, with no text; null when it was not read.</summary>
    public RerunBatch? Layout { get; init; }

    /// <summary>What opens the maps, raw texts and occurrences of the other items of the batch, each with its event; null when the batch was not read.</summary>
    public ConversationReading? Reading { get; init; }

    /// <summary>What the item held, sealed, when it was read.</summary>
    internal RerunItemSource.StoredItem? Sealed { get; init; }

    /// <summary>Whether the item and its batch read again hold what they held: the same sealed columns and map of the item, and the same items of the batch, each with the same map.</summary>
    internal bool Holds(RerunItemSource.StoredItem again, RerunBatch layout) => Sealed is { } held && held.Same(again) && Layout is { } batch && batch.Same(layout);

    /// <summary>The version and how many occurrences; never a text.</summary>
    public override string ToString() => $"RerunSource {{ StoredVersion = {StoredVersion}, Occurrences = {Occurrences?.Count} }}";
}
