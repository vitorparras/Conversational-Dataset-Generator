namespace Core.Persistence.Content.Campaigning;

/// <summary>What became of an act of the curation on a campaign: its opening, its closing, the new draw of what was left, the lookup of a code, the request to export its set, the decision on it, the release of what stops it and its delivery.</summary>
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

    /// <summary>What the page showed is no longer so — what was left, who can receive it, the lookups of the code or the set to export —, and nothing was written.</summary>
    Changed,

    /// <summary>The campaign has no such code, and nothing was written.</summary>
    LabelUnknown,

    /// <summary>The campaign is not closed in the domain, and nothing was written.</summary>
    NotClosed,

    /// <summary>The domain holds no such request to export, and nothing was written.</summary>
    RequestUnknown,

    /// <summary>Who decides is who asked for the export, and nothing was written.</summary>
    OwnRequest,

    /// <summary>The request to export was already decided, and nothing was written.</summary>
    AlreadyDecided,

    /// <summary>The request to export is still to be checked, or its check found the set changed or did not read it, and nothing was written: it can only be refused.</summary>
    CheckForbids,

    /// <summary>The person did not approve the export, or the approval no longer holds, and nothing was written.</summary>
    NotApprover,

    /// <summary>The request to export has no such finding still to be released, and nothing was written.</summary>
    FindingUnknown,

    /// <summary>The person did not ask for the export, and nothing was written.</summary>
    NotRequester,

    /// <summary>The approval of the export no longer holds, and nothing was written.</summary>
    NotApproved,

    /// <summary>What was made now is not what the last production made, or that one is not ready, and nothing was written: it has to be produced again.</summary>
    Outdated,

    /// <summary>The export was already delivered, and nothing was written.</summary>
    AlreadyDelivered,

    /// <summary>The mark drawn is of another delivery, and nothing was written: another one has to be drawn.</summary>
    MarkTaken,
}
