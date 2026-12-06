using Core.Persistence.Custody.Verification;

namespace Core.Host.Endpoints;

/// <summary>
/// The answer of verifying the chain against a seal: the links, told apart from the seal, and what that verification protects in the situation the installation declared.
/// It carries no content of any event; a seal that does not hold is told here and in the log, and when it is one of this installation the statement says the failure was recorded.
/// </summary>
/// <param name="Passed">Whether every link of the chain held.</param>
/// <param name="EventsRead">How many events the verification read.</param>
/// <param name="FirstInconsistent">The sequence of the first inconsistent event; null when the links held.</param>
/// <param name="Blocked">Whether writing stays blocked after this verification, which <see cref="Passed" /> alone does not say.</param>
/// <param name="Seal">How the chain stands against the seal.</param>
/// <param name="Situation">Where the installation declared it keeps the seal.</param>
/// <param name="Protection">What this verification protects against in that situation.</param>
/// <param name="Warning">The warning of the manual situation, when no seal was ever recorded or the last is older than seven days; null otherwise.</param>
internal sealed record SealVerificationShown(bool Passed, long EventsRead, long? FirstInconsistent, bool Blocked, SealStanding Seal, string Situation, string Protection, string? Warning)
{
    internal static SealVerificationShown Of(ChainVerification verification, SealComparison seal, SealSituation situation, string? warning) =>
        new(
            verification.Passed,
            verification.EventsRead,
            verification.FirstInconsistent?.Sequence,
            verification.Blocked,
            new SealStanding(seal.Holds, seal.Outcome.ToString(), seal.Statement, seal.Sealed.SealedAt, seal.Sealed.Events),
            situation.ToString(),
            seal.Outcome is SealOutcome.OtherInstallation or SealOutcome.NotAuthentic ? SealProtection.NotCompared : SealProtection.Of(situation, seal.Sealed.SealedAt),
            warning);
}
