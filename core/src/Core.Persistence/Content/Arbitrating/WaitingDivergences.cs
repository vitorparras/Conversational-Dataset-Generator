namespace Core.Persistence.Content.Arbitrating;

/// <summary>What waits for who arbitrates in a domain, and what was already found undecidable there.</summary>
/// <param name="ByCampaign">How many are open in each campaign that has any, over every page, without those of an item the person annotated.</param>
/// <param name="Open">The ones of the page, the oldest first.</param>
/// <param name="Undecidable">The items resolved as undecidable, by campaign and reason.</param>
public sealed record WaitingDivergences(IReadOnlyList<CampaignDivergences> ByCampaign, IReadOnlyList<OpenDivergence> Open, IReadOnlyList<UndecidableCount> Undecidable)
{
    /// <summary>The page read, which is the last one when the one asked is past it.</summary>
    public int Page { get; init; } = 1;

    /// <summary>How many pages there are, at least one.</summary>
    public int PageCount { get; init; } = 1;
}
