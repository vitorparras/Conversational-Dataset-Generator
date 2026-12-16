namespace Core.Annotation.Tests;

/// <summary>The scope of an annotation comes from the material and from what was read of it, with the block named by its items.</summary>
public sealed class ReadingScopeTests
{
    // The identifiers do not follow the order of the material, as in a batch read again.
    private static readonly long[] Material = [40, 10, 30, 20, 70, 50, 60, 90, 80];

    [Theory]
    [InlineData(30, 40, 20)]
    [InlineData(50, 70, 90)]
    [InlineData(80, 80, 80)]
    public void BlockIsNamedByItsFirstAndLastItem(long item, long first, long last)
    {
        var scope = ReadingScope.OfBlock(Material, item, [item], blockSize: 4);

        Assert.Equal(new ReadingScope(first, last, NeighbourRead: false, ItemsRead: 1), scope);
    }

    [Theory]
    [InlineData(new long[] { 40, 10, 30, 20 }, false)]
    [InlineData(new long[] { 40, 10, 30, 20, 70 }, true)]
    [InlineData(new long[] { 80 }, true)]
    public void NeighbourIsReadOnlyWithAnItemOutsideTheBlock(long[] read, bool neighbour)
    {
        var scope = ReadingScope.OfBlock(Material, item: 10, read, blockSize: 4);

        Assert.Equal((neighbour, read.Length), (scope.NeighbourRead, scope.ItemsRead));
    }

    [Fact]
    public void NothingOpenedIsTheBlockOfTheItemWithNothingRead() =>
        Assert.Equal(new ReadingScope(40, 20, NeighbourRead: false, ItemsRead: 0), ReadingScope.OfBlock(Material, item: 10, [], blockSize: 4));

    [Fact]
    public void WholeNamesNoBlockAndSaysHowMuchWasRead() =>
        Assert.Equal(new ReadingScope(null, null, null, ItemsRead: 5), ReadingScope.OfWhole([40, 10, 30, 20, 70]));

    [Fact]
    public void ItemOutsideTheMaterialHasNoBlock()
    {
        var refused = Assert.Throws<ArgumentException>("item", () => ReadingScope.OfBlock(Material, item: 11, [], blockSize: 4));

        Assert.Contains("not of the material", refused.Message, StringComparison.Ordinal);
    }
}
