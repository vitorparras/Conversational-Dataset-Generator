namespace Core.Persistence.Content.Campaigning;

/// <summary>What became of the opening or of the closing of a campaign.</summary>
public enum CampaignOutcome
{
    /// <summary>It was done, with its event.</summary>
    Done,

    /// <summary>Something is missing or wrong in the declaration, and nothing was written.</summary>
    Defective,

    /// <summary>The person does not curate the domain, and nothing was written.</summary>
    NotCuration,

    /// <summary>The campaign is not open in the domain, and nothing was written.</summary>
    NotOpen,

    /// <summary>The chain did not take the event, and nothing was written.</summary>
    NotRecorded,
}
