namespace Core.Persistence.Ingestion;

/// <summary>The totals of a filter of the stock and the page shown of it, read from one picture of the stock, so that the page never counts what the totals do not.</summary>
/// <param name="Totals">How many items the filter leaves over all its pages, and in how many batches.</param>
/// <param name="Page">The page shown, from one: the one asked, or the last when the one asked is past it.</param>
/// <param name="Rows">The items of that page.</param>
public sealed record CollectionPage(CollectionTotals Totals, int Page, IReadOnlyList<CollectionEntry> Rows);
