namespace Core.Agreement.Tests;

/// <summary>The counts two measurements in a row are weighed by, with the difference that the first two alone would give away.</summary>
public sealed class MeasurementPartsTests
{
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

        Assert.Equal([2, 1, 1, 3, 2, 1], MeasurementParts.Of(readings));
    }

    [Fact]
    public void NothingReadIsNothingCounted() => Assert.Equal([0, 0, 0, 0, 0, 0], MeasurementParts.Of([]));
}
