namespace Core.Persistence.Ingestion;

/// <summary>How many items the filter of the stock leaves over all its pages, and in how many batches.</summary>
/// <param name="Items">The items.</param>
/// <param name="Batches">The batches those items come from.</param>
public sealed record CollectionTotals(long Items, long Batches);
