using Core.Agreement;
using Core.Persistence.Content.Measuring;

namespace Core.Host.Campaigning;

/// <summary>Measures the readings the database keeps by the rules of the agreement, which know nothing of the database.</summary>
internal static class CampaignReadingsMeasure
{
    /// <inheritdoc cref="CampaignMeasuring" />
    internal static MeasuredCampaign Measure(CampaignReadings campaign)
    {
        ItemReading[] readings = [.. campaign.Readings.Select(Of)];
        var axes = campaign.AxisValues.Select(Split).GroupBy(value => value.Axis, StringComparer.Ordinal).Select(axis => new MeasuredAxis(axis.Key, [.. axis.Select(value => value.Value)]));
        var conventions = new CampaignConventions(campaign.EveryReplicated ? ReplicatedCounting.Every : ReplicatedCounting.Once, [.. axes], campaign.Suggestion)
        {
            Returning = campaign.Returning,
            Categories = campaign.Categories,
        };
        var counted = campaign.Counted;
        return new MeasuredCampaign(
            MeasurementText.Of(CampaignMeasure.Of(readings, conventions)), MeasurementText.Places, ReadingsDigest.Of(readings), MeasurementParts.Of(readings, conventions))
        {
            Diverged = MeasurementParts.Diverged(readings, conventions.ReplicatedCounting, (first, second) => DivergenceRule.Of(first, second, counted.Categories, counted.Principal, counted.Axes).Count > 0),
        };
    }

    private static ItemReading Of(CampaignReading reading) =>
        new(reading.ItemId, reading.Person, reading.Categories, reading.Principal, reading.PrincipalDerived, reading.FirstOccurrence)
        {
            Dimensions = reading.AxisValues.Select(Split).ToDictionary(value => value.Axis, value => value.Value, StringComparer.Ordinal),
            Provenance = Enum.Parse<ReadingProvenance>(reading.Provenance, ignoreCase: true),
            SecondPass = reading.SecondPass,
        };

    private static (string Axis, string Value) Split(string written) => written.Split('/') is [var axis, var value] ? (axis, value) : throw new FormatException("A value of a dimension is the dimension, a slash and the value.");
}
