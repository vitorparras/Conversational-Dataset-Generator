namespace Core.Agreement.Tests;

/// <summary>What each person says of an item twice is weighed against themselves and never against another (docs/requisitos/011-anotacoes-independentes.md).</summary>
public sealed class ConsistencyTests
{
    private static readonly ItemReading[] First =
        [Readings.Of(1, "P1", "a"), Readings.Of(1, "P2", "a"), Readings.Of(2, "P1", "a"), Readings.Of(2, "P2", "b"), Readings.Of(3, "P1", "a")];

    [Fact]
    public void ConsistencyIsPerLabel()
    {
        ItemReading[] readings = [.. First, Again(1, "P1", "a"), Again(2, "P1", "b"), Again(2, "P2", "b")];

        var measured = Measure(readings, new() { ["P2"] = 1, ["P1"] = 3 });

        Assert.Equal(["P1", "P2"], measured.Consistency.Select(person => person.Person));
        Assert.Equal([(1, 2, Fraction.Of(1, 2)), (0, 1, Fraction.Of(1, 1))], measured.Consistency.Select(person => (person.NotReturned, person.All.Base.Items, person.All.Total.Value)));
    }

    [Fact]
    public void SecondReadingLeavesTheMeasuresBetweenPeopleAsTheyWere()
    {
        var before = Measure(First, new() { ["P1"] = 3 });

        var after = Measure([.. First, Again(1, "P1", "b"), Again(3, "P1", "a")], new() { ["P1"] = 3 });

        Assert.Equal(MeasurementText.Of(before with { Consistency = [] }), MeasurementText.Of(after with { Consistency = [] }));
    }

    [Fact]
    public void AcceptedSuggestionsLeaveTheSecondResultOfThePerson()
    {
        ItemReading[] readings = [Readings.Of(1, "P1", "a"), Again(1, "P1", "a") with { Provenance = ReadingProvenance.Accepted }, Readings.Of(2, "P1", "a"), Again(2, "P1", "b")];

        var person = Assert.Single(Measure(readings, new() { ["P1"] = 2 }).Consistency);

        Assert.Equal((2, 1), (person.All.Base.Items, person.WithoutAccepted.Base.Items));
        Assert.Equal((Fraction.Of(1, 2), Fraction.Of(0, 1)), (person.All.Total.Value, person.WithoutAccepted.Total.Value));
    }

    [Fact]
    public void WhatNobodyReadAgainIsCountedAndMeasuresNothing()
    {
        var person = Assert.Single(Measure(First, new() { ["P1"] = 3 }).Consistency);

        Assert.Equal((3, 0), (person.NotReturned, person.All.Base.Items));
        Assert.Null(person.All.Total.Value);
    }

    private static CampaignMeasurement Measure(ItemReading[] readings, Dictionary<string, int> returning) =>
        CampaignMeasure.Of(readings, new CampaignConventions(ReplicatedCounting.Once, [], SuggestionOffered: true) { Returning = returning });

    private static ItemReading Again(long item, string person, string category) => Readings.Of(item, person, category) with { SecondPass = true };
}
