namespace Core.Export.Tests;

/// <summary>What is told when the set there would be now is not the one asked for.</summary>
public sealed class ExportComparisonTests
{
    private static readonly ExportSelection Asked = new()
    {
        Version = "ensaio-1",
        Items = ["ZQX1", "ZQX2", "ZQX3"],
        Undecidable = ["ZQX4"],
        LeftOut = [new("reason:zqx-motivo", 1)],
        StaleSpans = 1,
        Categories = [new("zqx-cat-a", 2), new("zqx-cat-b", 1)],
        Digest = "aa11",
    };

    [Fact]
    public void SameDigestHasNoDifference() => Assert.Empty(ExportComparison.Of(Asked, Asked with { Items = [.. Asked.Items] }));

    [Fact]
    public void DifferenceIsToldByCountsAndNamesNoItem()
    {
        var found = Asked with
        {
            Items = ["ZQX1"],
            Undecidable = [],
            LeftOut = [new(ExportItem.Emptied, 3)],
            StaleSpans = 4,
            Categories = [new("zqx-cat-a", 1), new("zqx-cat-b", 1)],
            Digest = "bb22",
        };

        var told = ExportComparison.Of(Asked, found);

        Assert.Equal(
            [new("items", 3, 1), new("undecidable", 1, 0), new("stale_spans", 1, 4), new("emptied", 0, 3), new("reason:zqx-motivo", 1, 0), new("zqx-cat-a", 2, 1)],
            told);
        Assert.DoesNotContain(told, difference => difference.Name.Contains("ZQX", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("aa11", "bb22")]
    [InlineData(null, "bb22")]
    [InlineData(null, null)]
    public void SameCountsWithAnotherDigestStillDiffer(string? asked, string? found) =>
        Assert.Equal([new ExportDifference(ExportComparison.Content, 3, 3)], ExportComparison.Of(Asked with { Digest = asked }, Asked with { Digest = found }));
}
