using Core.Persistence.Custody;

namespace Core.Persistence.Tests.Custody;

/// <summary>Which steps have a factory of their own and cannot be recorded as a plain event: each step there is, one by one, so that a step missing from the set or added to it is caught.</summary>
public sealed class EventsOfTheirOwnTests
{
    private static readonly CustodyStep[] OwnFactory =
    [
        CustodyStep.Correction, CustodyStep.VerifyChain, CustodyStep.ItemEmptied, CustodyStep.ItemEmptyingRefused, CustodyStep.EpochRotated, CustodyStep.DomainCreated,
        CustodyStep.SealRecorded, CustodyStep.DomainLabelRotated, CustodyStep.SignInAccepted, CustodyStep.SignInRefused, CustodyStep.KeyLossDeclared,
        CustodyStep.RecoveryTested, CustodyStep.VerifyGuarantees, CustodyStep.OwnerWindowOpened, CustodyStep.OwnerWindowClosed, CustodyStep.Restored,
        CustodyStep.RestoreRehearsed, CustodyStep.DomainLabelRevoked, CustodyStep.DomainRewrapped, CustodyStep.BatchOpened, CustodyStep.BatchClosed,
        CustodyStep.PasswordChanged, CustodyStep.ConfigurationSubmitted, CustodyStep.ConfigurationApproved, CustodyStep.ConfigurationRefused,
        CustodyStep.ConfigurationInForce, CustodyStep.ConfigurationNotApplied, CustodyStep.BatchSampled, CustodyStep.BatchReviewed, CustodyStep.BatchSanitized,
        CustodyStep.SanitizationRerun, CustodyStep.ItemResanitized, CustodyStep.ItemCleared, CustodyStep.BatchPseudonymized, CustodyStep.ReversalRequested,
        CustodyStep.ReversalRequestRefused, CustodyStep.ReversalAuthorized, CustodyStep.ReversalAuthorizationRefused, CustodyStep.ReversalDeclined,
        CustodyStep.ReversalRevealed, CustodyStep.ReversalDenied, CustodyStep.DomainGranted, CustodyStep.DomainGrantRevoked,
        CustodyStep.PasswordResetIssued, CustodyStep.AccessRefused, CustodyStep.CustodianDeclared, CustodyStep.MetricsRead, CustodyStep.AnnotationRecorded,
        CustodyStep.AssignmentMade, CustodyStep.AssignmentRemoved, CustodyStep.AssignmentRefused,
        CustodyStep.ReportRecorded, CustodyStep.ReportConfirmed, CustodyStep.ReportRejected,
        CustodyStep.TaxonomyChangeDeclared,
        CustodyStep.CampaignOpened, CustodyStep.CampaignClosed, CustodyStep.CampaignRedistributed, CustodyStep.CampaignLabelRead,
        CustodyStep.DivergenceOpened, CustodyStep.DivergenceResolved,
        CustodyStep.MeasurementRecorded, CustodyStep.ExampleWithheld, CustodyStep.TaxonomyExamplesChecked, CustodyStep.OpinionIssued,
        CustodyStep.LanguageServiceRestarted, CustodyStep.LanguageServiceNotRestarted,
        CustodyStep.DateShiftDrawn, CustodyStep.ExportRequested, CustodyStep.ExportApproved, CustodyStep.ExportRefused, CustodyStep.ExportProduced, CustodyStep.ExportBlocked, CustodyStep.ExportReleased,
        CustodyStep.TamperingRecorded, CustodyStep.TamperingDecided, CustodyStep.ExportDelivered,
        CustodyStep.GlossaryEntryWritten, CustodyStep.GlossaryDoubtRaised, CustodyStep.CriterionDecided,
        CustodyStep.GlossaryEntryCounted, CustodyStep.GlossaryDoubtCounted, CustodyStep.CriterionDecisionCounted, CustodyStep.ReadingRecorded
    ];

    public static TheoryData<CustodyStep> EveryStep => [.. Enum.GetValues<CustodyStep>()];

    [Theory]
    [MemberData(nameof(EveryStep))]
    public void StepIsKnownOnlyWhenItHasAFactoryOfItsOwn(CustodyStep step) =>
        Assert.Equal(OwnFactory.Contains(step), EventsOfTheirOwn.Has(step));

    [Fact]
    public void EveryStepFitsTheByteTheCheckReadsItAs() =>
        Assert.All(Enum.GetValues<CustodyStep>(), step => Assert.InRange((int)step, byte.MinValue, byte.MaxValue));

    [Fact]
    public void CheckingAStepAllocatesNothing()
    {
        _ = EventsOfTheirOwn.Has(CustodyStep.PersonCreated);
        var before = GC.GetAllocatedBytesForCurrentThread();

        _ = EventsOfTheirOwn.Has(CustodyStep.PersonCreated);

        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }
}
