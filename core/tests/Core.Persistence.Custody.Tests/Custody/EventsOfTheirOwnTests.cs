using Core.Persistence.Custody;

namespace Core.Persistence.Tests.Custody;

/// <summary>Which steps have a factory of their own and cannot be recorded as a plain event: each one of them, one by one, so that every branch of the check is held.</summary>
public sealed class EventsOfTheirOwnTests
{
    [Theory]
    [InlineData(CustodyStep.Correction)]
    [InlineData(CustodyStep.VerifyChain)]
    [InlineData(CustodyStep.ItemEmptied)]
    [InlineData(CustodyStep.ItemEmptyingRefused)]
    [InlineData(CustodyStep.EpochRotated)]
    [InlineData(CustodyStep.DomainCreated)]
    [InlineData(CustodyStep.SealRecorded)]
    [InlineData(CustodyStep.DomainLabelRotated)]
    [InlineData(CustodyStep.SignInAccepted)]
    [InlineData(CustodyStep.SignInRefused)]
    [InlineData(CustodyStep.KeyLossDeclared)]
    [InlineData(CustodyStep.RecoveryTested)]
    [InlineData(CustodyStep.VerifyGuarantees)]
    [InlineData(CustodyStep.OwnerWindowOpened)]
    [InlineData(CustodyStep.OwnerWindowClosed)]
    [InlineData(CustodyStep.Restored)]
    [InlineData(CustodyStep.RestoreRehearsed)]
    [InlineData(CustodyStep.DomainLabelRevoked)]
    [InlineData(CustodyStep.DomainRewrapped)]
    [InlineData(CustodyStep.BatchOpened)]
    [InlineData(CustodyStep.BatchClosed)]
    [InlineData(CustodyStep.PasswordChanged)]
    [InlineData(CustodyStep.ConfigurationSubmitted)]
    [InlineData(CustodyStep.ConfigurationApproved)]
    [InlineData(CustodyStep.ConfigurationRefused)]
    [InlineData(CustodyStep.ConfigurationInForce)]
    [InlineData(CustodyStep.ConfigurationNotApplied)]
    [InlineData(CustodyStep.BatchSampled)]
    [InlineData(CustodyStep.BatchReviewed)]
    [InlineData(CustodyStep.BatchSanitized)]
    [InlineData(CustodyStep.SanitizationRerun)]
    [InlineData(CustodyStep.ItemResanitized)]
    [InlineData(CustodyStep.ItemCleared)]
    [InlineData(CustodyStep.BatchPseudonymized)]
    [InlineData(CustodyStep.ReversalRequested)]
    [InlineData(CustodyStep.ReversalRequestRefused)]
    [InlineData(CustodyStep.ReversalAuthorized)]
    [InlineData(CustodyStep.ReversalAuthorizationRefused)]
    [InlineData(CustodyStep.ReversalDeclined)]
    [InlineData(CustodyStep.ReversalRevealed)]
    [InlineData(CustodyStep.ReversalDenied)]
    public void StepWithAFactoryOfItsOwnIsKnown(CustodyStep step) =>
        Assert.True(EventsOfTheirOwn.Has(step));

    [Theory]
    [InlineData(CustodyStep.PersonCreated)]
    [InlineData(CustodyStep.PersonDeactivated)]
    public void CommonStepIsNotKnown(CustodyStep step) =>
        Assert.False(EventsOfTheirOwn.Has(step));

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
