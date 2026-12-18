namespace Core.Persistence.Content.Campaigning;

/// <summary>When a campaign ends; the curation is the one that closes it.</summary>
public enum CampaignStop
{
    /// <summary>Every item is decided.</summary>
    AllDecided,

    /// <summary>A day declared.</summary>
    OnDate,
}
