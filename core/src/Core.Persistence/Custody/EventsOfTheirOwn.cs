namespace Core.Persistence.Custody;

/// <summary>The steps that have a factory of their own in <see cref="CustodyEvent" /> and cannot be recorded as a plain event, and the message that says so.</summary>
internal static class EventsOfTheirOwn
{
    internal const string Message =
        "A correction, a verification, an emptying, a rotation, the creation of a domain, a seal, an entry, the loss of a key, a rehearsal of the recovery, "
        + "a conference of the guarantees, a window of the owner, a restore, a rehearsal of it, a revocation of a label, a rewrap of a domain, "
        + "the opening, the sample, the review, the sanitization, the pseudonymization and the closing of a batch, the request of a rerun, the rerun of an item "
        + "and the access of the clearance to an item, "
        + "the request of a reversal, its refusal, its authorization, the refusal of it, its decline, its revelation and the denial of it "
        + "and the submission of a change of configuration, the decision on it and its being in force and its never being applied have an event of their own; "
        + "use Correction, Verification, Emptied, EmptyingRefused, EpochRotated, DomainCreated, DomainLabelRotated, DomainLabelRevoked, DomainRewrapped, SealRecorded, SignInAccepted, "
        + "SignInRefused, KeyLossDeclared, RecoveryRehearsed, GuaranteesVerified, OwnerWindowOpened, OwnerWindowClosed, Restored, RestoreRehearsed, BatchOpened, BatchAccepted, "
        + "BatchRejected, BatchSampled, BatchReviewed, BatchSanitized, BatchPseudonymized, SanitizationRerun, ItemResanitized, ItemCleared, "
        + "ReversalRequested, ReversalRequestRefused, ReversalRequestRefusedByScope, ReversalAuthorized, ReversalAuthorizationRefused, ReversalDeclined, ReversalRevealed, ReversalDenied, "
        + "ConfigurationSubmitted, ConfigurationDecided, ConfigurationInForce or ConfigurationNotApplied.";

    // Bytes, not steps: only a span of one-byte constants points at the data of the assembly; any other span of constants is built
    // through a runtime helper that allocates on every call while the code is not optimized, and an array allocates always (#1097).
    // A property and not a field: no static initializer that a mutant would outlive (#1086).
    private static ReadOnlySpan<byte> Steps =>
    [
        (byte)CustodyStep.Correction, (byte)CustodyStep.VerifyChain, (byte)CustodyStep.ItemEmptied, (byte)CustodyStep.ItemEmptyingRefused, (byte)CustodyStep.EpochRotated,
        (byte)CustodyStep.DomainCreated, (byte)CustodyStep.SealRecorded, (byte)CustodyStep.DomainLabelRotated, (byte)CustodyStep.SignInAccepted,
        (byte)CustodyStep.SignInRefused, (byte)CustodyStep.KeyLossDeclared, (byte)CustodyStep.RecoveryTested, (byte)CustodyStep.VerifyGuarantees,
        (byte)CustodyStep.OwnerWindowOpened, (byte)CustodyStep.OwnerWindowClosed, (byte)CustodyStep.Restored, (byte)CustodyStep.RestoreRehearsed,
        (byte)CustodyStep.DomainLabelRevoked, (byte)CustodyStep.DomainRewrapped, (byte)CustodyStep.BatchOpened, (byte)CustodyStep.BatchClosed,
        (byte)CustodyStep.PasswordChanged, (byte)CustodyStep.ConfigurationSubmitted, (byte)CustodyStep.ConfigurationApproved, (byte)CustodyStep.ConfigurationRefused,
        (byte)CustodyStep.ConfigurationInForce, (byte)CustodyStep.ConfigurationNotApplied, (byte)CustodyStep.BatchSampled, (byte)CustodyStep.BatchReviewed,
        (byte)CustodyStep.BatchSanitized, (byte)CustodyStep.SanitizationRerun, (byte)CustodyStep.ItemResanitized, (byte)CustodyStep.ItemCleared,
        (byte)CustodyStep.BatchPseudonymized, (byte)CustodyStep.ReversalRequested, (byte)CustodyStep.ReversalRequestRefused, (byte)CustodyStep.ReversalAuthorized,
        (byte)CustodyStep.ReversalAuthorizationRefused, (byte)CustodyStep.ReversalDeclined, (byte)CustodyStep.ReversalRevealed, (byte)CustodyStep.ReversalDenied
    ];

    /// <summary>Whether the step has a factory of its own.</summary>
    /// <param name="step">The step asked for as a plain event.</param>
    internal static bool Has(CustodyStep step) => Steps.Contains((byte)step);
}
