namespace Core.Agreement.Tests;

/// <summary>The counts two measurements in a row are weighed by, with the difference that the first two alone would give away.</summary>
public sealed class MeasurementPartsTests
{
    private static readonly CampaignConventions Conventions = new(ReplicatedCounting.Once, [], SuggestionOffered: true);

    [Fact]
    public void EachWayOfCountingTellsTheItemsWithAndWithoutTheAcceptedAndTheDifference()
    {
        ItemReading[] readings =
        [
            Readings.Of(1, "P1", "a") with { FirstOccurrence = 1 }, Readings.Of(1, "P2", "a") with { FirstOccurrence = 1 },
            Readings.Of(2, "P1", "a") with { FirstOccurrence = 1 }, Readings.Of(2, "P2", "a") with { FirstOccurrence = 1 },
            Readings.Of(3, "P1", "a"), Readings.Of(3, "P2", "a") with { Provenance = ReadingProvenance.Accepted },
            Readings.Of(4, "P1", "a"),
        ];

        Assert.Equal([2, 1, 1, 3, 2, 1], MeasurementParts.Of(readings, Conventions));
    }

    // Two of the three pairs differ, one of them on an item another occurrence stands for; the second reading of the same person is no pair.
    [Theory]
    [InlineData(ReplicatedCounting.Once, 1)]
    [InlineData(ReplicatedCounting.Every, 2)]
    public void DivergedAreTheItemsMeasuredWhoseReadingsDo(ReplicatedCounting counting, int diverged)
    {
        ItemReading[] readings =
        [
            Readings.Of(1, "P1", "a") with { FirstOccurrence = 1 }, Readings.Of(1, "P2", "b") with { FirstOccurrence = 1 },
            Readings.Of(2, "P1", "a") with { FirstOccurrence = 1 }, Readings.Of(2, "P2", "b") with { FirstOccurrence = 1 },
            Readings.Of(3, "P1", "a"), Readings.Of(3, "P2", "a"),
            Readings.Of(4, "P1", "a"), Readings.Of(4, "P1", "b") with { SecondPass = true },
        ];

        Assert.Equal(diverged, MeasurementParts.Diverged(readings, counting, (first, second) => first.Principal != second.Principal));
    }

    [Fact]
    public void NothingReadIsNothingCounted() => Assert.Equal([0, 0, 0, 0, 0, 0], MeasurementParts.Of([], Conventions));

    [Fact]
    public void EachPersonWithItemsToComeBackIsCountedApart()
    {
        ItemReading[] readings =
        [
            Readings.Of(1, "P1", "a"), Readings.Of(1, "P1", "b") with { SecondPass = true }, Readings.Of(1, "P2", "a"),
            Readings.Of(2, "P1", "a") with { Provenance = ReadingProvenance.Accepted }, Readings.Of(2, "P1", "a") with { SecondPass = true },
        ];

        var parts = MeasurementParts.Of(readings, Conventions with { Returning = new Dictionary<string, int> { ["P2"] = 1, ["P1"] = 3 } });

        Assert.Equal([1, 1, 0, 1, 1, 0, 1, 2, 1, 1, 1, 0, 0, 0], parts);
    }
}
