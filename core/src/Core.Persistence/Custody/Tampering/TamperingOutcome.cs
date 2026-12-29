namespace Core.Persistence.Custody.Tampering;

/// <summary>How the record of a tampering, or the decision on it, ended.</summary>
public enum TamperingOutcome
{
    /// <summary>It is in the chain.</summary>
    Recorded,

    /// <summary>The document is not a protocol number; nothing was written.</summary>
    NotADocument,

    /// <summary>The person does not hold the function the act asks for.</summary>
    WithoutFunction,

    /// <summary>Nothing recorded waits for the decision of the domain.</summary>
    NothingPending,

    /// <summary>Who decides is who recorded the tampering.</summary>
    SamePerson,

    /// <summary>Another tampering was recorded after the one the person read.</summary>
    Newer,

    /// <summary>The same document is already recorded and a domain has yet to decide on it.</summary>
    AlreadyRecorded,

    /// <summary>The chain did not take the event.</summary>
    NotRecorded,
}
