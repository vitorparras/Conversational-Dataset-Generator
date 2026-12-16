namespace Core.Persistence.Content.Reporting;

/// <summary>The decisions of one person on the open reports of an item, all of them at once.</summary>
/// <param name="PersonId">Who decides, who curates the domain.</param>
/// <param name="DomainId">The domain of the item.</param>
/// <param name="ItemId">The item.</param>
/// <param name="Spans">One decision for each span reported.</param>
public sealed record ItemDecision(long PersonId, int DomainId, long ItemId, IReadOnlyList<SpanDecision> Spans);
