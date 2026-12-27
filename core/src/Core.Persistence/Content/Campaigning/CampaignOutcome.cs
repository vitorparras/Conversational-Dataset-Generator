namespace Core.Persistence.Content.Campaigning;

/// <summary>What became of an act of the curation on a campaign: its opening, its closing, the new draw of what was left, the lookup of a code and the request to export its set.</summary>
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

    /// <summary>What the page showed is no longer so — what was left, who can receive it or the lookups of the code —, and nothing was written.</summary>
    Changed,

    /// <summary>The campaign has no such code, and nothing was written.</summary>
    LabelUnknown,

    /// <summary>The campaign is not closed in the domain, and nothing was written.</summary>
    NotClosed,
}
