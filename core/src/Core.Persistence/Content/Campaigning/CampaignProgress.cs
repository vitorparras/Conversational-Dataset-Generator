namespace Core.Persistence.Content.Campaigning;

/// <summary>How far the reading of a campaign went.</summary>
/// <param name="Items">The items of the campaign that still have their text.</param>
/// <param name="Decided">How many of them everyone it is assigned to has read, with no divergence left to resolve.</param>
/// <param name="InDivergence">How many of them have a divergence nobody resolved yet, the ones that still lack a reading included.</param>
public sealed record CampaignProgress(int Items, int Decided, int InDivergence = 0)
{
    /// <summary>The items that still lack a reading, in divergence or not; with none said, the ones neither decided nor in divergence.</summary>
    public int Lacking { get; init; } = Items - Decided - InDivergence;
}
