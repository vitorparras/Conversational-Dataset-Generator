namespace Core.Persistence.Custody.Verification;

/// <summary>How the chain stands against a seal; the ways it does not hold are told apart.</summary>
public enum SealOutcome
{
    /// <summary>The chain has the event the seal counts, and its digest is the sealed one; the chain may have grown since.</summary>
    Holds,

    /// <summary>The chain has no event at the sequence the seal counts: the last events were taken away, or the base is a shorter one.</summary>
    CountBelowSealed,

    /// <summary>The event at the sequence the seal counts has another digest: the base is another, coherent with itself.</summary>
    DigestDiffers,

    /// <summary>The seal was made by another installation, so it says nothing of this chain, which was not compared with it.</summary>
    OtherInstallation,

    /// <summary>The seal says it is of this installation, and its code is not the one the master key gives: it was made up or altered, or the key is another.</summary>
    NotAuthentic,
}
