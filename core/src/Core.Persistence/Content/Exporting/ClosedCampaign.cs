namespace Core.Persistence.Content.Exporting;

/// <summary>The campaign of a domain that closed last, the only one a request to export is made of.</summary>
/// <param name="Id">The campaign.</param>
/// <param name="Number">Its number in the domain.</param>
/// <param name="TaxonomyVersion">The version of the taxonomy it was opened under.</param>
/// <param name="ClosedAt">When it closed.</param>
/// <param name="IsLast">Whether no other opened after it; the opinions are given only on the last one.</param>
public sealed record ClosedCampaign(long Id, int Number, string TaxonomyVersion, DateTimeOffset ClosedAt, bool IsLast);
