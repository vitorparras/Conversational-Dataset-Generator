namespace Core.Persistence.Custody;

/// <summary>How an attempt to add an event ended; every value but <see cref="Appended" /> is a refusal that wrote nothing.</summary>
public enum CustodyOutcome
{
    /// <summary>The event is in the chain.</summary>
    Appended,

    /// <summary>The person named as author is not registered.</summary>
    ActorUnknown,

    /// <summary>The person named as author was deactivated.</summary>
    ActorDeactivated,

    /// <summary>The event to correct is not in the chain.</summary>
    CorrectedNotFound,

    /// <summary>Another writer reached the same link first; nothing was written, and whoever asked may ask again.</summary>
    Conflict,

    /// <summary>The server refused to change, remove or empty away an event of the chain; nothing was written, and the refusal carries no content of any event.</summary>
    Immutable,

    /// <summary>The last verification of the chain failed, so no event is added but a verification or the reading of content until the chain is restored; nothing was written.</summary>
    ChainBroken,

    /// <summary>A verdict that passed was refused because the last verdict recorded is a failure: only a restoration closes the chain again, so nothing was written and the refusal stays.</summary>
    PassedAfterFailure,

    /// <summary>A seal was to be recorded, but the chain has no event at the sequence it points at, or the digest of that event is not the seal's; nothing was written.</summary>
    SealNotOfTheChain,

    /// <summary>A reading by a person named no grant of that person valid at that instant; nothing was written.</summary>
    WithoutGrant,
}
