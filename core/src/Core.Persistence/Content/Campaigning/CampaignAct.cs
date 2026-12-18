namespace Core.Persistence.Content.Campaigning;

/// <summary>Who asks something of the campaigns, and in which domain.</summary>
/// <param name="DomainId">The domain, where the person holds a grant.</param>
/// <param name="PersonId">The person who asks.</param>
public sealed record CampaignAct(int DomainId, long PersonId);
