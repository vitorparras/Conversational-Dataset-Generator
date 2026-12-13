namespace Core.Persistence.Custody;

/// <summary>How a declaration of a custodian ended; every value but <see cref="Declared" /> is a refusal that wrote nothing.</summary>
public enum CustodianOutcome
{
    /// <summary>The person holds the guard from now on, and the previous holder, if any, is ended and kept.</summary>
    Declared,

    /// <summary>No person has the number, or the person is deactivated.</summary>
    PersonUnknown,

    /// <summary>The person holds the other guard, and one person never holds both.</summary>
    HoldsTheOtherRole,

    /// <summary>The chain of custody refused the event, so the declaration was undone.</summary>
    ChainRefused,
}
