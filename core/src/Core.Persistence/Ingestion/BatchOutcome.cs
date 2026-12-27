namespace Core.Persistence.Ingestion;

/// <summary>How an attempt to open or to close a batch ended; every value but the first three wrote nothing.</summary>
public enum BatchOutcome
{
    /// <summary>The batch was opened, with the event of its opening in the chain.</summary>
    Opened,

    /// <summary>The batch was accepted, with the event of its closing in the chain.</summary>
    Accepted,

    /// <summary>The batch was rejected, its content removed, with the event of its closing in the chain.</summary>
    Rejected,

    /// <summary>The chain refused the event, so nothing was written; <see cref="BatchResult.Refusal" /> says why.</summary>
    NotRecorded,

    /// <summary>The domain holds no such batch.</summary>
    NotFound,

    /// <summary>The batch was closed already: it closes once.</summary>
    AlreadyClosed,

    /// <summary>The motive is not a name of lowercase letters, digits and underscores, so the batch was left as it was.</summary>
    MotiveRefused,

    /// <summary>The person named to open the batch is not registered.</summary>
    AuthorUnknown,

    /// <summary>The domain named to open the batch is not registered.</summary>
    DomainUnknown,

    /// <summary>The condition declared to open the batch is not one the installation knows, so nothing was written.</summary>
    ConditionUnknown,

    /// <summary>The batch was not accepted: its sample was not reviewed, or the review found something, and no path accepts a batch without a review that found nothing.</summary>
    ReviewMissing,

    /// <summary>Another batch of the domain accepted the same file first, so this one was left open, with its items, for whoever closes it to reject.</summary>
    AlreadyReceived,

    /// <summary>An item of the sample is not cleared for the version it holds: the batch is not accepted while it is withheld.</summary>
    Withheld,

    /// <summary>The person named to open the batch holds no grant in force in the domain, so the database refused the batch and nothing was written.</summary>
    WithoutGrant,

    /// <summary>The batch was not accepted: the submission that opened it has not ended, so part of its material may be missing.</summary>
    Unfinished,

    /// <summary>The batch was not rejected as interrupted: the chain says its submission ended, so it is whole.</summary>
    SubmissionEnded,
}
