using Core.Ingestion.Measuring;

namespace Core.Ingestion.Tests.Measuring;

/// <summary>
/// What of a table of counts shows: a count above zero and below the limit of the domain is too small and hides; zero shows; and when any part hides, the total hides too, so that the
/// part hidden cannot be recalculated from the total and the parts shown.
/// </summary>
public sealed class SmallSliceRuleTests
{
    [Fact]
    public void CountBelowTheLimitIsSaidTooSmall()
    {
        var cut = SmallSliceRule.Of([4, 5, 12], 5);

        Assert.Equal([null, 5L, 12L], cut.Parts);
    }

    [Fact]
    public void HiddenPartCannotBeRecoveredFromTheTotal()
    {
        var cut = SmallSliceRule.Of([40, 2, 30], 5);

        Assert.Equal<long?>([40L, null, 30L], cut.Parts);
        Assert.Null(cut.Total);
    }

    [Fact]
    public void ZeroPointsAtNoItemAndShows()
    {
        var cut = SmallSliceRule.Of([0, 9, 0], 5);

        Assert.Equal<long?>([0L, 9L, 0L], cut.Parts);
        Assert.Equal((long?)9, cut.Total);
    }

    [Fact]
    public void TotalShowsWhenEveryPartShows()
    {
        var cut = SmallSliceRule.Of([5, 6, 7], 5);

        Assert.Equal<long?>([5L, 6L, 7L], cut.Parts);
        Assert.Equal((long?)18, cut.Total);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(1, 1)]
    [InlineData(4, 0)]
    [InlineData(4, 3)]
    [InlineData(5, 4)]
    public void EveryCountFromOneToTheLimitLessOneHides(long count, int shownBelow)
    {
        var cut = SmallSliceRule.Of([count], (int)count + 1 + shownBelow);

        Assert.Equal<long?>([null], cut.Parts);
        Assert.Null(cut.Total);
    }

    [Fact]
    public void LimitOfOneHidesNothing()
    {
        var cut = SmallSliceRule.Of([1, 2], 1);

        Assert.Equal<long?>([1L, 2L], cut.Parts);
        Assert.Equal((long?)3, cut.Total);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void LimitThatIsNotPositiveIsADefect(int limit) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => SmallSliceRule.Of([1], limit));

    [Fact]
    public void NegativeCountIsADefect() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => SmallSliceRule.Of([-1], 5));
}
