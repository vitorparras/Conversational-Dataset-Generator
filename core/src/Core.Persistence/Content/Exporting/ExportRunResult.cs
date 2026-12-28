using Core.Persistence.Custody;

namespace Core.Persistence.Content.Exporting;

/// <summary>What became of the closing of a production of an export.</summary>
/// <param name="Outcome">What became of it.</param>
public sealed record ExportRunResult(ExportRunOutcome Outcome)
{
    /// <summary>The check that stopped it, only when it was blocked.</summary>
    public ExportRunCheck? StoppedAt { get; init; }

    /// <summary>Why the chain did not record it, only when it did not.</summary>
    public CustodyResult? Refusal { get; init; }
}
