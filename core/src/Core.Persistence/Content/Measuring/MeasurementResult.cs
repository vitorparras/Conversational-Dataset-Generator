using Core.Persistence.Custody;

namespace Core.Persistence.Content.Measuring;

/// <summary>What became of the request of a measurement.</summary>
/// <param name="Outcome">What became of it.</param>
public sealed record MeasurementResult(MeasurementOutcome Outcome)
{
    /// <summary>Why the chain did not record the act.</summary>
    public CustodyResult? Refusal { get; init; }
}
