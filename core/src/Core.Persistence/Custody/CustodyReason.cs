namespace Core.Persistence.Custody;

/// <summary>The reasons a custody event may give; the list lives here only, so that no free text reaches the chain.</summary>
public enum CustodyReason
{
    /// <summary>An act of whoever administers, done on purpose.</summary>
    AdministrativeAct,

    /// <summary>The correction of what an earlier event recorded.</summary>
    CorrectionOfRecord,

    /// <summary>Protected content was opened by whoever the event names.</summary>
    ContentRead,

    /// <summary>The verification of the chain found every link whole.</summary>
    VerificationPassed,

    /// <summary>The verification of the chain found an event that does not hold.</summary>
    VerificationFailed,

    /// <summary>The emptying was asked for by the person the content is about.</summary>
    RemovalRequestedBySubject,

    /// <summary>The emptying was required by the contract with whoever handed the content over.</summary>
    ContractRequirement,

    /// <summary>The emptying was refused because its author does not hold the function that empties.</summary>
    AuthorWithoutFunction,

    /// <summary>The emptying was refused because the item had been emptied already.</summary>
    ItemAlreadyEmptied,

    /// <summary>The attempt to sign in was accepted.</summary>
    CredentialsAccepted,

    /// <summary>The attempt to sign in was refused because the password of the person was wrong.</summary>
    PasswordWrong,

    /// <summary>The attempt to sign in was refused for a name nobody goes by or an account that does not enter; the name typed is not kept.</summary>
    AccountNotRecognized,

    /// <summary>The batch of ingestion was accepted: what it holds is now part of the stock.</summary>
    BatchAccepted,

    /// <summary>The batch of ingestion was rejected: what it held was removed, and the motive is in the reference of the event.</summary>
    BatchRejected,

    /// <summary>The review of the sample of a batch found nothing.</summary>
    ReviewClean,

    /// <summary>The review of the sample of a batch found personal data not treated, and the whole batch was rejected.</summary>
    ReviewFound,

    /// <summary>The rerun produced the text the item already held.</summary>
    SanitizationIdentical,

    /// <summary>The rerun replaced the sanitized text of the item.</summary>
    SanitizationReplaced,

    /// <summary>The rerun was refused for the item; the queue keeps why.</summary>
    SanitizationRefused,

    /// <summary>A request to another version closed the item before it was treated, and nothing of it changed.</summary>
    SanitizationSuperseded,

    /// <summary>Who acted on a reversal does not hold the function it asks for.</summary>
    ReversalFunction,

    /// <summary>The request to reverse reached more than one marker in one item.</summary>
    ReversalScope,

    /// <summary>Who meant to authorize a reversal is who asked for it.</summary>
    ReversalSelf,

    /// <summary>The authorization of a revelation no longer holds.</summary>
    ReversalExpired,

    /// <summary>The authorization of a revelation was already used.</summary>
    ReversalUsed,

    /// <summary>The item of a revelation was emptied, and its map is gone.</summary>
    ReversalEmptied,

    /// <summary>The review of the sample of a batch stopped at an item without the pseudonymized text, and the whole batch was rejected; it found no personal data.</summary>
    ReviewRefused,

    /// <summary>The review of the sample of a batch stopped at an item withheld, not cleared for the version it holds, and the whole batch was rejected; it read no text and found no
    /// personal data.</summary>
    ReviewWithheld,

    /// <summary>The function of the person of the session does not reach the route, or reaches it in no domain granted.</summary>
    RouteNotReached,

    /// <summary>The route declares no access, so nobody reaches it.</summary>
    NoAccessDeclared,

    /// <summary>Counts of a domain were read, and no text of it.</summary>
    CountsRead,

    /// <summary>The person an item would be assigned to holds no grant to annotate in the domain.</summary>
    AssigneeWithoutGrant,
}
