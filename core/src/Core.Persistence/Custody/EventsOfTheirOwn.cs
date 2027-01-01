namespace Core.Persistence.Custody;

/// <summary>The steps that have a factory of their own in <see cref="CustodyEvent" /> and cannot be recorded as a plain event, and the message that says so.</summary>
internal static class EventsOfTheirOwn
{
    internal const string Message =
        "A correction, a verification, an emptying, a rotation, the creation of a domain, a seal, an entry, the loss of a key, a rehearsal of the recovery, "
        + "a conference of the guarantees, a window of the owner, a restore, a rehearsal of it, a revocation of a label, a rewrap of a domain, "
        + "the opening, the sample, the review, the sanitization, the pseudonymization and the closing of a batch, the request of a rerun, the rerun of an item "
        + "and the access of the clearance to an item, "
        + "the request of a reversal, its refusal, its authorization, the refusal of it, its decline, its revelation and the denial of it, "
        + "the submission of a change of configuration, the decision on it and its being in force and its never being applied, "
        + "the grant of a domain and its revocation, the reset of a password by a link, the refusal of a route, the declaration of a custodian, the reading of counts, the recording of an annotation and of a reading, the assignment of items, its removal and its refusal, the report of personal data and the decision on it, the declaration of a change of the taxonomy, the opening, the redistribution, the closing and the reading of a code of a campaign, the opening and the resolution of a divergence, the measurement of a campaign, the opinion on its set, the withholding of an example, the check of a version of the taxonomy back in use, the restart of the language service, the draw of the shift of the dates, the request of an export, the decision on it and the end of a production of it have an event of their own; "
        + "use Correction, Verification, Emptied, EmptyingRefused, EpochRotated, DomainCreated, DomainLabelRotated, DomainLabelRevoked, DomainRewrapped, SealRecorded, SignInAccepted, "
        + "SignInRefused, KeyLossDeclared, RecoveryRehearsed, GuaranteesVerified, OwnerWindowOpened, OwnerWindowClosed, Restored, RestoreRehearsed, BatchOpened, BatchAccepted, "
        + "BatchRejected, BatchSampled, BatchReviewed, BatchSanitized, BatchPseudonymized, SanitizationRerun, ItemResanitized, ItemCleared, "
        + "ReversalRequested, ReversalRequestRefused, ReversalRequestRefusedByScope, ReversalAuthorized, ReversalAuthorizationRefused, ReversalDeclined, ReversalRevealed, ReversalDenied, "
        + "ConfigurationSubmitted, ConfigurationDecided, ConfigurationInForce, ConfigurationNotApplied, DomainGranted, DomainGrantRevoked, PasswordResetIssued, AccessRefused, CustodianDeclared, MetricsRead, AnnotationRecorded, AssignmentMade, AssignmentRemoved, ReportRecorded, ReportRejected, TaxonomyChangeDeclared, CampaignOpened, CampaignClosed, CampaignRedistributed, CampaignLabelRead, DivergenceOpened, DivergenceResolved, MeasurementRecorded, ExampleWithheld, TaxonomyExamplesChecked, OpinionIssued, LanguageServiceRestart, DateShiftDrawn, ExportRequested, ExportDecided, ExportRunEnded, ExportReleased, TamperingRecorded, TamperingDecided, ExportDelivered, GlossaryEntryWritten, GlossaryDoubtRaised, CriterionDecided or ReadingRecorded.";

    // A property over one-byte constants: the span points at the assembly data, so nothing allocates, and no static initializer outlives a mutant.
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
        (byte)CustodyStep.ReversalAuthorizationRefused, (byte)CustodyStep.ReversalDeclined, (byte)CustodyStep.ReversalRevealed, (byte)CustodyStep.ReversalDenied,
        (byte)CustodyStep.DomainGranted, (byte)CustodyStep.DomainGrantRevoked, (byte)CustodyStep.PasswordResetIssued, (byte)CustodyStep.AccessRefused,
        (byte)CustodyStep.CustodianDeclared, (byte)CustodyStep.MetricsRead, (byte)CustodyStep.AnnotationRecorded,
        (byte)CustodyStep.AssignmentMade, (byte)CustodyStep.AssignmentRemoved, (byte)CustodyStep.AssignmentRefused,
        (byte)CustodyStep.ReportRecorded, (byte)CustodyStep.ReportConfirmed, (byte)CustodyStep.ReportRejected,
        (byte)CustodyStep.TaxonomyChangeDeclared,
        (byte)CustodyStep.CampaignOpened, (byte)CustodyStep.CampaignClosed, (byte)CustodyStep.CampaignRedistributed, (byte)CustodyStep.CampaignLabelRead,
        (byte)CustodyStep.DivergenceOpened, (byte)CustodyStep.DivergenceResolved,
        (byte)CustodyStep.MeasurementRecorded,
        (byte)CustodyStep.ExampleWithheld, (byte)CustodyStep.TaxonomyExamplesChecked, (byte)CustodyStep.OpinionIssued,
        (byte)CustodyStep.LanguageServiceRestarted, (byte)CustodyStep.LanguageServiceNotRestarted, (byte)CustodyStep.DateShiftDrawn, (byte)CustodyStep.ExportRequested,
        (byte)CustodyStep.ExportApproved, (byte)CustodyStep.ExportRefused, (byte)CustodyStep.ExportProduced, (byte)CustodyStep.ExportBlocked, (byte)CustodyStep.ExportReleased,
        (byte)CustodyStep.TamperingRecorded, (byte)CustodyStep.TamperingDecided, (byte)CustodyStep.ExportDelivered,
        (byte)CustodyStep.GlossaryEntryWritten, (byte)CustodyStep.GlossaryDoubtRaised, (byte)CustodyStep.CriterionDecided,
        (byte)CustodyStep.GlossaryEntryCounted, (byte)CustodyStep.GlossaryDoubtCounted, (byte)CustodyStep.CriterionDecisionCounted,
        (byte)CustodyStep.ReadingRecorded,
    ];

    /// <summary>Whether the step has a factory of its own.</summary>
    /// <param name="step">The step asked for as a plain event.</param>
    internal static bool Has(CustodyStep step) => Steps.Contains((byte)step);
}
