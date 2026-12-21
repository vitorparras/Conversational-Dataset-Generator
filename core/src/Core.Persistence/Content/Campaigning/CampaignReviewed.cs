namespace Core.Persistence.Content.Campaigning;

/// <summary>What the page that reviews a declaration showed of the domain, so that the opening tells what changed since.</summary>
/// <param name="Version">The version of the taxonomy shown.</param>
/// <param name="Items">How many items of the form were shown.</param>
public sealed record CampaignReviewed(string Version, long Items);
