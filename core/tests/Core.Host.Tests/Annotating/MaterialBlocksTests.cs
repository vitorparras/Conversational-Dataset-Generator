using Core.Host.Marking;
using Core.Persistence.Content.Reading;
using Core.Persistence.Content.Writing;

namespace Core.Host.Tests.Annotating;

/// <summary>The cut of a material in blocks of four (P22), its order and its filter by author, and the search that counts the findings of each block (P23).</summary>
public sealed class MaterialBlocksTests
{
    private const string First = "PESSOA_00000001";
    private const string Second = "PESSOA_00000002";

    private static readonly IReadOnlyList<MaterialPart> Nine = [.. Enumerable.Range(0, 9).Select(at => Part(at, at % 2 == 0 ? First : Second))];

    [Fact]
    public void NineItemsFillThreeBlocksOfFourAndTheLastHoldsTheRest()
    {
        Assert.Equal(3, MaterialBlocks.CountOf(Nine.Count));
        Assert.Equal(new long[] { 100, 101, 102, 103 }, Ids(MaterialBlocks.In(Nine, 1)));
        Assert.Equal(new long[] { 108 }, Ids(MaterialBlocks.In(Nine, 3)));
    }

    [Fact]
    public void MaterialWithNoItemStillHasItsOneBlock() => Assert.Equal(1, MaterialBlocks.CountOf(0));

    [Theory]
    [InlineData(4, 1)]
    [InlineData(5, 2)]
    [InlineData(8, 2)]
    public void FullBlockOpensNoEmptyOneAfterIt(int items, int blocks) => Assert.Equal(blocks, MaterialBlocks.CountOf(items));

    [Theory]
    [InlineData(100, 1)]
    [InlineData(103, 1)]
    [InlineData(104, 2)]
    [InlineData(108, 3)]
    [InlineData(999, 1)]
    public void BlockOfTheItemIsTheOneThatHoldsIt(long item, int block) => Assert.Equal(block, MaterialBlocks.BlockOf(Nine, item));

    [Fact]
    public void NewestFirstReversesTheOrderAndTheAuthorNarrowsIt()
    {
        Assert.Equal(new long[] { 108, 107, 106 }, Ids(MaterialBlocks.Ordered(Nine, newestFirst: true, author: null)).Take(3));
        Assert.Equal(new long[] { 101, 103, 105, 107 }, Ids(MaterialBlocks.Ordered(Nine, newestFirst: false, author: Second)));
        Assert.Equal(new long[] { 107, 105, 103, 101 }, Ids(MaterialBlocks.Ordered(Nine, newestFirst: true, author: Second)));
    }

    [Fact]
    public void AuthorsAreListedOnceInTheOrderTheyFirstSpeak() =>
        Assert.Equal(new[] { Second, First }, MaterialBlocks.AuthorsOf([Part(0, Second), Part(1, First), Part(2, Second)]));

    [Fact]
    public void SearchCountsTheFindingsOfEachBlockCaseAsideAndAnItemNotReadCountsNothing()
    {
        var texts = new Dictionary<long, string> { [100] = "zqx Frase zqx frase", [105] = "frase", [108] = "nada" };

        Assert.Equal(new[] { 2, 1, 0 }, MaterialBlocks.FoundByBlock(Nine, texts, "FRASE"));
    }

    [Fact]
    public void PiecesMarkEachFindingAndKeepTheTextAround()
    {
        Assert.Equal(
            new (string, bool)[] { ("a ", false), ("Zqx", true), (" b ", false), ("zqx", true) },
            MaterialBlocks.Pieces("a Zqx b zqx", "zqx"));
        Assert.Equal(new (string, bool)[] { ("sem termo", false) }, MaterialBlocks.Pieces("sem termo", null));
        Assert.Equal(new (string, bool)[] { (string.Empty, false) }, MaterialBlocks.Pieces(string.Empty, "zqx"));
    }

    [Fact]
    public void WithinCutsThePiecesAtTheLimitsAndKeepsWhatWasFound()
    {
        var pieces = MaterialBlocks.Pieces("a Zqx b zqx", "zqx");

        Assert.Equal(new (string, bool)[] { ("qx", true), (" b", false) }, MaterialBlocks.Within(pieces, 3, 7));
        Assert.Equal(pieces, MaterialBlocks.Within(pieces, 0, 11));
        Assert.Empty(MaterialBlocks.Within(pieces, 5, 5));
    }

    private static MaterialPart Part(int position, string author) => new(100 + position, "conversation", new ItemStructure(position, AuthorMarker: author), Emptied: false);

    private static long[] Ids(IEnumerable<MaterialPart> parts) => [.. parts.Select(part => part.ItemId)];
}
