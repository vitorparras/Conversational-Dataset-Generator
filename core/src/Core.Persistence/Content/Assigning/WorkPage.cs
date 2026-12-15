namespace Core.Persistence.Content.Assigning;

/// <summary>A page of what a person still has to annotate, with the totals read from the same picture of it.</summary>
/// <param name="Totals">How much there is over all the pages, whatever the filter.</param>
/// <param name="Page">The page shown, from one: the one asked, or the last when the one asked is past it.</param>
/// <param name="PageCount">How many pages the filter leaves, at least one.</param>
/// <param name="Items">The items of the page.</param>
public sealed record WorkPage(WorkTotals Totals, int Page, int PageCount, IReadOnlyList<AssignedItem> Items);
