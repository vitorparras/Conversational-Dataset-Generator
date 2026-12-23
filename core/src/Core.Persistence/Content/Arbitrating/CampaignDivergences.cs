namespace Core.Persistence.Content.Arbitrating;

/// <summary>How many divergences wait in a campaign.</summary>
/// <param name="Campaign">The number of the campaign in the domain.</param>
/// <param name="Items">How many are open, at least one.</param>
/// <param name="Oldest">When the oldest of them was opened.</param>
public sealed record CampaignDivergences(int Campaign, int Items, DateTimeOffset Oldest);
