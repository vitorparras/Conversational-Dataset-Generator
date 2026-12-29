namespace Core.Host.Releasing;

/// <summary>How the handing over of an export ended.</summary>
public enum ReleaseHandoverOutcome
{
    /// <summary>The delivery was recorded, and the file may leave.</summary>
    Done,

    /// <summary>The file was already taken.</summary>
    AlreadyTaken,

    /// <summary>The approval ran out.</summary>
    Ended,

    /// <summary>The set is no longer the one produced.</summary>
    Changed,

    /// <summary>Something stops the set now.</summary>
    Impeded,

    /// <summary>What the program writes now is not what the last production wrote.</summary>
    Outdated,

    /// <summary>The last audit of the files, with the manifest whole, found what stops them.</summary>
    Stopped,

    /// <summary>What is of this delivery alone, its mark or the top of the chain, reads as what the audit looks for; the next delivery has others.</summary>
    Coincided,

    /// <summary>The chain did not take the reading or the delivery, or a key was not read.</summary>
    NotRecorded,

    /// <summary>The person may not take it.</summary>
    NotOfThisPerson,
}
