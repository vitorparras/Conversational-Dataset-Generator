namespace Core.Persistence.Content.Campaigning;

/// <summary>How far the reading of a campaign went.</summary>
/// <param name="Items">The items of the campaign that still have their text.</param>
/// <param name="Decided">How many of them everyone of the campaign who still annotates has read.</param>
public sealed record CampaignProgress(int Items, int Decided)
{
    /// <summary>The items that still lack a reading.</summary>
    public int Lacking => Items - Decided;
}
