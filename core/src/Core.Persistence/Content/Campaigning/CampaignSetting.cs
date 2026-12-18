namespace Core.Persistence.Content.Campaigning;

/// <summary>What the running system has in force in the domain, which a campaign freezes or asks for.</summary>
/// <param name="TaxonomyVersion">The version of the taxonomy in force, or null with none.</param>
/// <param name="Suggests">Whether a mechanism of suggestion is configured.</param>
public sealed record CampaignSetting(string? TaxonomyVersion, bool Suggests);
