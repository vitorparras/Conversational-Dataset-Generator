using Core.Persistence.Custody;
using Core.Persistence.Custody.Verification;

namespace Core.Persistence.Tests.Verification;

/// <summary>
/// Whether writing stays blocked after a verification (#1056): a failure of the links or of the seal that the chain took blocks it, as does a verdict refused because the last one failed;
/// links that hold with a passing verdict recorded, or a failure the chain did not take, do not.
/// </summary>
public sealed class ChainVerificationBlockedTests
{
    [Theory]
    [InlineData(false, false, CustodyOutcome.Appended, false)]
    [InlineData(false, true, CustodyOutcome.Appended, true)]
    [InlineData(true, false, CustodyOutcome.Appended, true)]
    [InlineData(false, false, CustodyOutcome.PassedAfterFailure, true)]
    [InlineData(false, false, CustodyOutcome.ChainBroken, true)]
    [InlineData(false, true, CustodyOutcome.Conflict, false)]
    public void WritingIsBlockedOnlyWhenAFailureStandsInTheChain(bool linkBroken, bool sealFails, CustodyOutcome recorded, bool blocked)
    {
        var verification = new ChainVerification
        {
            Scope = VerificationScope.Installation,
            EventsRead = 3,
            VerifiedAt = DateTimeOffset.UnixEpoch,
            FirstInconsistent = linkBroken ? new InconsistentEvent(2, ChainInconsistency.DigestMismatch) : null,
            Recorded = new CustodyResult { Outcome = recorded },
            Seal = new SealComparison { Sealed = ChainSeal.Of(DateTimeOffset.UnixEpoch, 4, new byte[32]), Outcome = SealOutcome.CountBelowSealed, Fails = sealFails },
        };

        Assert.Equal(blocked, verification.Blocked);
    }
}
