namespace Core.Persistence.Custody.Verification;

/// <summary>The chain against the seal someone brought from outside the control of the database: how it stands, and the words for whoever operates. It carries no content of any event.</summary>
public sealed record SealComparison
{
    /// <summary>The seal the chain was compared with.</summary>
    public required ChainSeal Sealed { get; init; }

    /// <summary>How the chain stands against it.</summary>
    public required SealOutcome Outcome { get; init; }

    /// <summary>The standing in words, for whoever operates.</summary>
    public string Statement =>
        string.Join(' ', new[] { SealWords.Of(Outcome), OriginUnknown ? SealWords.NoInstallation : null, Fails ? SealWords.Blocked : null, BeforeRestoration ? SealWords.BeforeRestoration : null }
            .OfType<string>());

    /// <summary>Whether the origin was to be told and the seal, from before the identifier, does not say it.</summary>
    internal bool OriginUnknown { get; init; }

    /// <summary>Whether the seal is one this installation made and the chain does not hold it, so that the verification fails; once recorded, whether the chain took the failure.</summary>
    internal bool Fails { get; init; }

    /// <summary>Whether the seal is one this installation made before a restoration and counts past the copy put back, so that it only warns.</summary>
    internal bool BeforeRestoration { get; init; }

    /// <summary>Whether the chain has the event sealed with the digest sealed.</summary>
    public bool Holds => Outcome == SealOutcome.Holds;
}
