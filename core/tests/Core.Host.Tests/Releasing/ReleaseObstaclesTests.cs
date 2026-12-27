using Core.Export;
using Core.Host.Endpoints;
using Core.Host.Releasing;

namespace Core.Host.Tests.Releasing;

/// <summary>What each refusal says on the screen, and where it leads.</summary>
public sealed class ReleaseObstaclesTests
{
    public static TheoryData<ExportRefusalKind> EveryKind => [.. Enum.GetValues<ExportRefusalKind>()];

    [Theory]
    [MemberData(nameof(EveryKind))]
    public void EveryRefusalHasItsWords(ExportRefusalKind kind)
    {
        var obstacle = ReleaseObstacles.Of(new ExportRefusal(kind) { Names = ["zqx-nome"], Measured = 2, Limit = 3 }, ReleaseCase.View(ReleaseCase.Standing));

        Assert.All([obstacle.Name, obstacle.Detail, obstacle.Where], words => Assert.False(string.IsNullOrWhiteSpace(words)));
        Assert.DoesNotContain(kind.ToString(), $"{obstacle.Name} {obstacle.Detail}", StringComparison.Ordinal);
    }

    [Fact]
    public void RefusalNobodyWroteWordsForIsNotShownAsAnother() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => ReleaseObstacles.Of(new ExportRefusal((ExportRefusalKind)99), ReleaseCase.View(ReleaseCase.Standing)));

    [Theory]
    [InlineData(ExportRefusalKind.WithoutOpinion)]
    [InlineData(ExportRefusalKind.OutdatedOpinion)]
    [InlineData(ExportRefusalKind.NotReady)]
    public void OpinionOfACampaignThatIsNoLongerTheLastIsNotAskedFor(ExportRefusalKind kind)
    {
        var last = ReleaseCase.View(ReleaseCase.Standing);
        var superseded = last with { Campaign = last.Campaign with { IsLast = false } };

        var (asked, told) = (ReleaseObstacles.Of(new ExportRefusal(kind), last), ReleaseObstacles.Of(new ExportRefusal(kind), superseded));

        Assert.Equal(ScreenPaths.Opinion, asked.Href);
        Assert.DoesNotContain(ReleaseObstacles.Superseded, asked.Detail, StringComparison.Ordinal);
        Assert.Equal(ScreenPaths.Campaign, told.Href);
        Assert.EndsWith(ReleaseObstacles.Superseded, told.Detail, StringComparison.Ordinal);
    }

    // A ratio over the limit by less than a hundredth would be told as the limit itself.
    [Fact]
    public void RatioOverTheLimitIsNeverToldAsTheLimit()
    {
        var refusal = new ExportRefusal(ExportRefusalKind.TooUneven) { Measured = 3.001m, Limit = 3 };

        Assert.Equal("A maior tem 3,01 vezes a menor; o limite é 3.", ReleaseObstacles.Of(refusal, ReleaseCase.View(ReleaseCase.Standing)).Detail);
    }
}
