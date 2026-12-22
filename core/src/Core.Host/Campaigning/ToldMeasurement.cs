using Core.Agreement;
using Core.Persistence.Content.Measuring;

namespace Core.Host.Campaigning;

/// <summary>A measurement kept and what may be told of it.</summary>
/// <param name="Kept">The measurement, with the base it was made over.</param>
/// <param name="Shown">Its results; none when it covers few items.</param>
/// <param name="Diagnosed">Whether it says where the divergence sits, which the first ones kept do not.</param>
public sealed record ToldMeasurement(Measurement Kept, ShownMeasurement? Shown, bool Diagnosed)
{
    /// <summary>Every measurement of a campaign, the last first, each told given the ones made before it.</summary>
    /// <param name="kept">The measurements, the last first.</param>
    /// <param name="limit">The limit of the small slice of the domain.</param>
    internal static IReadOnlyList<ToldMeasurement> Of(IReadOnlyList<Measurement> kept, int limit)
    {
        List<CampaignMeasurement> read = [.. kept.Reverse().Select(one => MeasurementText.Parse(one.Results))];
        return [.. kept.Select((one, index) => new ToldMeasurement(one, MeasurementDisclosure.Of(read[..(read.Count - index)], limit), read[read.Count - index - 1].Diagnosis is not null))];
    }
}
