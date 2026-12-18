namespace Core.Persistence.Content.Campaigning;

/// <summary>The campaign open in a domain, as who annotates needs it.</summary>
/// <param name="Id">The identifier of the campaign.</param>
/// <param name="Suggests">Whether it shows a suggestion to who annotates.</param>
public sealed record OpenCampaign(long Id, bool Suggests);
