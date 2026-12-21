using Core.Persistence.Custody;

namespace Core.Persistence.Content.Arbitrating;

/// <summary>What became of the resolution of a divergence.</summary>
/// <param name="Outcome">What became of it.</param>
public sealed record ResolutionResult(ResolutionOutcome Outcome)
{
    /// <summary>Why the chain did not record it.</summary>
    public CustodyResult? Refusal { get; init; }
}
