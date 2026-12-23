namespace Core.Persistence.Content.Campaigning;

/// <summary>What the page that reviews a declaration showed of the domain, so that the opening tells what changed since.</summary>
/// <param name="Version">The version of the taxonomy shown.</param>
/// <param name="Items">The digest of the items of the form that were counted.</param>
public sealed record CampaignReviewed(string Version, string Items);
