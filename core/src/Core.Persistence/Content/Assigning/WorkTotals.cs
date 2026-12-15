namespace Core.Persistence.Content.Assigning;

/// <summary>How much a person still has to annotate in a domain.</summary>
/// <param name="Items">The items, those with a draft among them.</param>
/// <param name="Drafted">How many of them hold a draft of the person.</param>
public sealed record WorkTotals(long Items, long Drafted);
