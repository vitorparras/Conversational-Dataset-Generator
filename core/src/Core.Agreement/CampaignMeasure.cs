namespace Core.Agreement;

/// <summary>Measures a campaign whole: every measure over every first reading, again without the labels that only accepted a suggestion, and each person against themselves.</summary>
public static class CampaignMeasure
{
    /// <exception cref="ArgumentException">The readings are refused by one of the measures.</exception>
    public static CampaignMeasurement Of(IReadOnlyCollection<ItemReading> readings, CampaignConventions conventions) =>
        Between([.. readings.Where(reading => !reading.SecondPass)], conventions) with { Consistency = ConsistencyMeasure.Of(readings, conventions) };

    private static CampaignMeasurement Between(List<ItemReading> readings, CampaignConventions conventions)
    {
        var items = readings.Where(reading => reading.Item is not null).GroupBy(reading => reading.Item).Select(item => item.ToList()).ToList();
        return new CampaignMeasurement(
            [.. items.CountBy(item => item.Count).OrderBy(read => read.Key).Select(read => new ItemsOfReadings(read.Key, read.Value))],
            Over(readings, conventions),
            Over([.. readings.Where(reading => !IsAccepted(reading))], conventions),
            new SuggestionUse(
                conventions.SuggestionOffered,
                Accepted: Count(items, ReadingProvenance.Accepted),
                Corrected: Count(items, ReadingProvenance.Corrected),
                Created: Count(items, ReadingProvenance.Created),
                OnlyAccepted: items.Count(item => item.TrueForAll(IsAccepted))))
        {
            Diagnosis = DiagnosisMeasure.Of(readings, conventions),
        };
    }

    private static MeasuredAgreement Over(IReadOnlyCollection<ItemReading> readings, CampaignConventions conventions) =>
        new(
            ObservedAgreementMeasure.Of(readings, conventions.ReplicatedCounting),
            AlphaMeasure.Of(readings, conventions.ReplicatedCounting),
            KappaMeasure.OfEachPair(readings, conventions.ReplicatedCounting),
            DimensionMeasure.Of(readings, conventions.ReplicatedCounting, conventions.Axes));

    private static bool IsAccepted(ItemReading reading) => reading.Provenance == ReadingProvenance.Accepted;

    private static int Count(List<List<ItemReading>> items, ReadingProvenance provenance) => items.Sum(item => item.Count(reading => reading.Provenance == provenance));
}
