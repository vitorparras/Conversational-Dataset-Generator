namespace Core.Agreement;

/// <summary>The counts one measurement of a campaign is weighed against the next by: each must stay the same or change by the limit of the small slice, or the two tell what one alone hides.</summary>
public static class MeasurementParts
{
    /// <summary>
    /// For each way of counting the replicated messages, the items measured, the ones measured without the suggestions accepted, and the difference between the two, always in this order. Then, for each person
    /// with items to come back, in the order of their codes, the ones not read again, the ones compared, the ones compared without the suggestions accepted, and the difference between these two.
    /// </summary>
    public static IReadOnlyList<int> Of(IReadOnlyCollection<ItemReading> readings, CampaignConventions conventions)
    {
        List<ItemReading> first = [.. readings.Where(reading => !reading.SecondPass)];
        return
        [
            .. new[] { ReplicatedCounting.Once, ReplicatedCounting.Every }.SelectMany(counting => Counted(first, counting)),
            .. ConsistencyMeasure.Of(readings, conventions).SelectMany(Counted),
        ];
    }

    private static int[] Counted(PersonConsistency person)
    {
        var (all, withoutAccepted) = (person.All.Base.Items, person.WithoutAccepted.Base.Items);
        return [person.NotReturned, all, withoutAccepted, all - withoutAccepted];
    }

    private static int[] Counted(IReadOnlyCollection<ItemReading> readings, ReplicatedCounting counting)
    {
        var all = Items(readings, counting);
        var withoutAccepted = Items([.. readings.Where(reading => reading.Provenance != ReadingProvenance.Accepted)], counting);
        return [all, withoutAccepted, all - withoutAccepted];
    }

    private static int Items(IReadOnlyCollection<ItemReading> readings, ReplicatedCounting counting) => MeasuredItems.Select(readings, counting).Base.Items;
}
