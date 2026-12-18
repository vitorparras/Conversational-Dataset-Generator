namespace Core.Persistence.Content.Campaigning;

/// <summary>What the domain has now for a campaign to open on.</summary>
/// <param name="Setting">What the running system has in force.</param>
/// <param name="Annotators">Who annotates in the domain, by name.</param>
/// <param name="Items">How many items of the form asked a campaign would take.</param>
/// <param name="AnotherOpen">Whether a campaign is open already.</param>
public sealed record CampaignGround(CampaignSetting Setting, IReadOnlyList<CampaignPerson> Annotators, long Items, bool AnotherOpen);
