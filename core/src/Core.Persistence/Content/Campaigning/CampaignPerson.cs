namespace Core.Persistence.Content.Campaigning;

/// <summary>A person who annotates, or may annotate, in a campaign.</summary>
/// <param name="Id">The identifier of the person.</param>
/// <param name="Name">The name they sign in with.</param>
public sealed record CampaignPerson(long Id, string Name);
