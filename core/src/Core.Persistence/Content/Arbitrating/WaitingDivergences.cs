namespace Core.Persistence.Content.Arbitrating;

/// <summary>What waits for who arbitrates in a domain, and what was already found undecidable there.</summary>
/// <param name="Open">The divergences open, the oldest first, without those of an item the person annotated.</param>
/// <param name="Undecidable">The items resolved as undecidable, by campaign and reason.</param>
public sealed record WaitingDivergences(IReadOnlyList<OpenDivergence> Open, IReadOnlyList<UndecidableCount> Undecidable);
