using Core.Ingestion.Contracts.Measuring;

namespace Core.Ingestion.Tests.Measuring;

/// <summary>When counts already published give way to newer ones, so that comparing two readings never tells a change smaller than the limit of the small slice.</summary>
public sealed class SuccessiveCountsRuleTests
{
    private const int Limit = 5;

    [Theory]
    [InlineData(20, 25)]
    [InlineData(20, 26)]
    [InlineData(20, 15)]
    [InlineData(0, 5)]
    public void PartThatChangedByTheLimitGivesWay(long before, long now) => Assert.True(SuccessiveCountsRule.Replaces([before], [now], Limit));

    [Theory]
    [InlineData(20, 21)]
    [InlineData(20, 24)]
    [InlineData(20, 16)]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    public void PartThatChangedByLessKeepsThePublished(long before, long now) => Assert.False(SuccessiveCountsRule.Replaces([before], [now], Limit));

    [Fact]
    public void OnePartThatChangedByLessKeepsThemAll() => Assert.False(SuccessiveCountsRule.Replaces([20, 10, 7], [30, 14, 7], Limit));

    [Fact]
    public void PartThatStayedKeepsNothingBack() => Assert.True(SuccessiveCountsRule.Replaces([20, 10, 7], [30, 10, 7], Limit));

    [Fact]
    public void ReadingWithNothingNewReplacesNothing() => Assert.False(SuccessiveCountsRule.Replaces([20, 10], [20, 10], Limit));

    [Fact]
    public void PartsThatChangedByTheSameToOppositeSidesAreEachWeighed() => Assert.False(SuccessiveCountsRule.Replaces([20, 10], [22, 8], Limit));

    [Fact]
    public void CampaignTotalThatChangedByLessKeepsThePublished()
    {
        // Ten items gain a second reading and one is emptied: each count moves by ten or stays, but the total moves by the one emptied.
        var before = CampaignParts.Of(decided: 512, waiting: 20, twice: 214, items: 1240);
        var now = CampaignParts.Of(decided: 522, waiting: 9, twice: 224, items: 1239);

        Assert.False(SuccessiveCountsRule.Replaces(before, now, Limit));
    }

    [Fact]
    public void LimitOfOneLetsAnyChangeThrough() => Assert.True(SuccessiveCountsRule.Replaces([20], [21], 1));

    [Fact]
    public void ReadingsOfOtherPartsAreRefused()
    {
        var refusal = Assert.Throws<ArgumentException>("current", () => SuccessiveCountsRule.Replaces([20], [20, 5], Limit));

        Assert.StartsWith("The two readings have the same parts.", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ReadingsNotGivenAreRefused()
    {
        Assert.Throws<ArgumentNullException>("published", () => SuccessiveCountsRule.Replaces(null!, [20], Limit));
        Assert.Throws<ArgumentNullException>("current", () => SuccessiveCountsRule.Replaces([20], null!, Limit));
    }

    [Fact]
    public void FirstReadingPublishes() => Assert.True(SuccessiveCountsRule.Publishes(null, [0, 1, 2], Limit));

    [Fact]
    public void LaterReadingPublishesOnlyWhatReplacesThePublished() =>
        Assert.Equal((false, true), (SuccessiveCountsRule.Publishes([20, 10], [21, 10], Limit), SuccessiveCountsRule.Publishes([20, 10], [25, 10], Limit)));

    [Fact]
    public void LimitBelowOneIsRefused() => Assert.Throws<ArgumentOutOfRangeException>(() => SuccessiveCountsRule.Replaces([20], [25], 0));
}
