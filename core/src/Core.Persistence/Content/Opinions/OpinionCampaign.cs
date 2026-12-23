namespace Core.Persistence.Content.Opinions;

/// <summary>The campaign an opinion is of.</summary>
/// <param name="Id">The campaign.</param>
/// <param name="Number">Its place among the campaigns of the domain, from one.</param>
public sealed record OpinionCampaign(long Id, int Number);
