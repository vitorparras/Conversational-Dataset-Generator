using Core.Persistence.Custody;

namespace Core.Persistence.Content.Measuring;

/// <summary>The measurements kept of a campaign, as they were read.</summary>
/// <param name="Outcome">What became of the reading.</param>
public sealed record MeasurementSeries(SeriesOutcome Outcome)
{
    /// <summary>The measurements, the last first; none unless they were read.</summary>
    public IReadOnlyList<Measurement> Measurements { get; init; } = [];

    /// <summary>The campaign measured; none unless they were read.</summary>
    public NumberedCampaign? Campaign { get; init; }

    /// <summary>The campaign the domain opened before it; none before the second.</summary>
    public NumberedCampaign? Before { get; init; }

    /// <summary>The items read more than once the progress is telling, while the campaign was never measured; none when it tells no such count, nor after the first measurement.</summary>
    public long? ReadTwice { get; init; }

    /// <summary>Why the chain did not record the reading.</summary>
    public CustodyResult? Refusal { get; init; }
}
