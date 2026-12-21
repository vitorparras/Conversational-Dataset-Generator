using Core.Persistence.Custody;

namespace Core.Persistence.Content.Measuring;

/// <summary>The measurements kept of a campaign, as they were read.</summary>
/// <param name="Outcome">What became of the reading.</param>
public sealed record MeasurementSeries(SeriesOutcome Outcome)
{
    /// <summary>The measurements, the last first; none unless they were read.</summary>
    public IReadOnlyList<Measurement> Measurements { get; init; } = [];

    /// <summary>Why the chain did not record the reading.</summary>
    public CustodyResult? Refusal { get; init; }
}
