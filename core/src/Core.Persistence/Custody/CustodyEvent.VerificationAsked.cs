using Core.Persistence.Custody.Verification;

namespace Core.Persistence.Custody;

public sealed partial record CustodyEvent
{
    /// <summary>
    /// The event of a verification of the chain that someone asked for: the same verdict as <see cref="Verification(long, long?)" />, still written by the system as the chain requires of the step,
    /// with the id of whoever asked in the reference, so that the history of the verifications says who asked.
    /// </summary>
    /// <param name="eventsRead">How many events the verification read.</param>
    /// <param name="firstInconsistent">The sequence of the first inconsistent event; null when the chain held.</param>
    /// <param name="requestedBy">The id of whoever asked.</param>
    public static CustodyEvent Verification(long eventsRead, long? firstInconsistent, long requestedBy) =>
        Verification(eventsRead, firstInconsistent) with { Reference = RequesterReference.Of(requestedBy) };

    /// <summary>The event of a verification whose links held and whose seal, of this installation, did not: a failure that points at no event, with the motive after who asked.</summary>
    internal static CustodyEvent SealFailed(long eventsRead, SealOutcome motive, long? requestedBy) =>
        new(CustodyAuthor.System, new CustodyItem(CustodyItemKind.CustodyChain, eventsRead), CustodyStep.VerifyChain, CustodyReason.VerificationFailed)
        {
            Reference = SealFailureReference.Of(RequesterReference.Of(requestedBy), motive),
        };
}
