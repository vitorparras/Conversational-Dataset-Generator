namespace Core.Agreement;

/// <summary>The counts one measurement of a campaign is weighed against the next by: each must stay the same or change by the limit of the small slice, or the two tell what one alone hides.</summary>
public static class MeasurementParts
{
    /// <summary>
    /// For each way of counting the replicated messages, the items measured, the ones measured without the suggestions accepted, and the difference between the two, always in this order.
    /// </summary>
    public static IReadOnlyList<int> Of(IReadOnlyCollection<ItemReading> readings) =>
        [.. new[] { ReplicatedCounting.Once, ReplicatedCounting.Every }.SelectMany(counting => Counted(readings, counting))];

    private static int[] Counted(IReadOnlyCollection<ItemReading> readings, ReplicatedCounting counting)
    {
        var all = Items(readings, counting);
        var withoutAccepted = Items([.. readings.Where(reading => reading.Provenance != ReadingProvenance.Accepted)], counting);
        return [all, withoutAccepted, all - withoutAccepted];
    }

    private static int Items(IReadOnlyCollection<ItemReading> readings, ReplicatedCounting counting) => MeasuredItems.Select(readings, counting).Base.Items;
}
