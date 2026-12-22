using Core.Agreement;
using Core.Persistence.Content.Measuring;

namespace Core.Host.Campaigning;

/// <summary>A measurement kept and what may be told of it.</summary>
/// <param name="Kept">The measurement, with the base it was made over.</param>
/// <param name="Shown">Its results; none when its base is hidden.</param>
/// <param name="Diagnosed">Whether it says where the divergence sits, which the first ones kept do not.</param>
public sealed record ToldMeasurement(Measurement Kept, ShownMeasurement? Shown, bool Diagnosed)
{
    /// <summary>Why its results are not shown, if they are not.</summary>
    public Concealment Withheld { get; private init; }

    /// <summary>Every measurement of a campaign, the last first, each told given the ones made before it.</summary>
    /// <param name="kept">The measurements, the last first.</param>
    /// <param name="limit">The limit of the small slice of the domain.</param>
    internal static IReadOnlyList<ToldMeasurement> Of(IReadOnlyList<Measurement> kept, int limit)
    {
        List<(Measurement Kept, CampaignMeasurement Results)> read = [.. kept.Select(one => (one, MeasurementText.Parse(one.Results)))];
        return [.. read.Select((one, index) => Of(one.Kept, [.. read[index..].Select(earlier => earlier.Results).Reverse()], [.. read[index..].Select(earlier => earlier.Kept.ReadTwice).OfType<int>()], limit))];
    }

    private static ToldMeasurement Of(Measurement kept, IReadOnlyList<CampaignMeasurement> measurements, int[] readTwice, int limit) =>
        new(kept, MeasurementDisclosure.Of(measurements, limit, readTwice), measurements[^1].Diagnosis is not null) { Withheld = MeasurementDisclosure.OfTheBase(measurements[^1], limit, readTwice) };
}
