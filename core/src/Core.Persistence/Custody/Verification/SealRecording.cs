namespace Core.Persistence.Custody.Verification;

/// <summary>The answer of recording the seal: the seal made, and what the chain answered when the event of the record was added.</summary>
public sealed record SealRecording
{
    /// <summary>What the chain answered: appended with its sequence, the one of the record already made of the same seal, or the reason it was not.</summary>
    public required CustodyResult Recorded { get; init; }

    /// <summary>The seal the record is of; null when the event was not added, because then nothing was sealed.</summary>
    public ChainSeal? Seal { get; init; }

    /// <summary>Why the seal is not one of this installation, as the verification tells it; null when its origin did not refuse it.</summary>
    public SealOutcome? Origin { get; init; }
}
