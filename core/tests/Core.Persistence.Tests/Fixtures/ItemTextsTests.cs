namespace Core.Persistence.Tests.Fixtures;

/// <summary>What the tests that write items count on from the texts they are given.</summary>
public sealed class ItemTextsTests
{
    [Fact]
    public void MarkerIsNeverGivenTwice()
    {
        // Drawn one by one from the hundred million, this many would hold about fifty pairs.
        const int given = 100_000;

        var markers = Enumerable.Range(0, given).AsParallel().Select(_ => ItemTexts.Marker()).ToHashSet(StringComparer.Ordinal);

        Assert.Equal(given, markers.Count);
    }
}
