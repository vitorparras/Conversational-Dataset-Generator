using Core.Ingestion.Contracts.Residue;
using Core.Persistence.Content.Exporting;

namespace Core.Host.Releasing;

/// <summary>Where a production is, and why it stopped or waits there, without a word of the material.</summary>
/// <param name="At">The check being made, or the one that stopped it.</param>
public sealed record ReleaseProgressNote(ExportRunCheck At)
{
    /// <summary>The production.</summary>
    public long Run { get; init; }

    /// <summary>What would leave as it was measured, with everything that stops it; none when a failure stopped the production, or when it could not be measured.</summary>
    public ReleaseView? View { get; init; }

    /// <summary>What the audit found that only warns, each kind once.</summary>
    public IReadOnlyList<ResidueKind> Warnings { get; init; } = [];

    /// <summary>How many records the names of their own conversation were not looked for in.</summary>
    public int Unchecked { get; init; }

    /// <summary>In how many of the texts that leave the names were not looked for by the service; none when the audit was not made.</summary>
    public int? Unanswered { get; init; }

    /// <summary>Whether it waits to be made again from the start, since what kept it may pass.</summary>
    public bool IsPutOff { get; init; }

    /// <summary>Whether the seal could not be sent.</summary>
    public bool IsUnsealed { get; init; }
}
