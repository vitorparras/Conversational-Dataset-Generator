namespace Core.Agreement;

/// <summary>Measures each person against themselves, over the items that came back to them, by the same observed agreement two people are measured by.</summary>
internal static class ConsistencyMeasure
{
    /// <summary>One result for each person given an item to come back, in the order of their codes.</summary>
    public static IReadOnlyList<PersonConsistency> Of(IReadOnlyCollection<ItemReading> readings, CampaignConventions conventions) =>
        [.. conventions.Returning.OrderBy(drawn => drawn.Key, StringComparer.Ordinal).Select(drawn => Of(drawn.Key, drawn.Value, readings, conventions.ReplicatedCounting))];

    private static PersonConsistency Of(string person, int drawn, IReadOnlyCollection<ItemReading> readings, ReplicatedCounting counting)
    {
        var own = readings.Where(reading => reading.Person == person && reading.Item is not null).ToList();
        var again = own.Where(reading => reading.SecondPass).Select(reading => reading.Item).ToHashSet();

        // The measure takes one reading of each person, so the second goes under a code of its own.
        List<ItemReading> twice = [.. own.Where(reading => again.Contains(reading.Item)).Select(reading => reading.SecondPass ? reading with { Person = person + "/2" } : reading)];
        return new PersonConsistency(
            person,
            drawn - again.Count,
            ObservedAgreementMeasure.Of(twice, counting),
            ObservedAgreementMeasure.Of([.. twice.Where(reading => reading.Provenance != ReadingProvenance.Accepted)], counting));
    }
}
