using Core.Ingestion.Contracts.Residue;

namespace Core.Persistence.Content.Exporting;

/// <summary>A finding of the check of a request, as the list shows it.</summary>
/// <param name="Item">The item; none when it was in no item, or when the item was emptied since.</param>
/// <param name="Kind">What it is.</param>
/// <param name="IsEmptied">Whether the item was emptied since.</param>
public sealed record ListedFinding(long? Item, ResidueKind Kind, bool IsEmptied);
