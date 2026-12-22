using Core.Ingestion.Measuring;

namespace Core.Ingestion.Tests.Measuring;

/// <summary>
/// What of a table of counts shows: a count above zero and below the limit of the domain is too small and hides; zero shows; and when any part hides, the total hides too, so that the
/// part hidden cannot be recalculated from the total and the parts shown.
/// </summary>
public sealed class SmallSliceRuleTests
{
    // A count beside one another screen shows, with the limit of five: the difference of 0 and of the limit shows, of 1 and of the limit less one does not, on both sides.
    [Theory]
    [InlineData(20, 20, true)]
    [InlineData(21, 20, false)]
    [InlineData(19, 20, false)]
    [InlineData(24, 20, false)]
    [InlineData(16, 20, false)]
    [InlineData(25, 20, true)]
    [InlineData(15, 20, true)]
    [InlineData(6, 5, false)]
    [InlineData(10, 5, true)]
    public void CountBesideOneShownElsewhereShowsByTheLimitOfTheDifference(long count, long elsewhere, bool shows) => Assert.Equal(shows, SmallSliceRule.ShowsBeside(count, elsewhere, 5));

    // The other screen hides its count below the limit, or has none: there is nothing to subtract from.
    [Theory]
    [InlineData(5L, 4L)]
    [InlineData(5L, 1L)]
    [InlineData(6L, null)]
    public void CountBesideOneHiddenOrMissingElsewhereShows(long count, long? elsewhere) => Assert.True(SmallSliceRule.ShowsBeside(count, elsewhere, 5));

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

    [Fact]
    public void WithTheTotalKnownTheHiddenPartTakesTheNextSmallestAlong()
    {
        var cut = SmallSliceRule.WithTotalKnown([40, 2, 30], 5);

        Assert.Equal<long?>([40L, null, null], cut.Parts);
        Assert.Equal([2], cut.Along);
        Assert.Null(cut.Total);
    }

    [Fact]
    public void WithTheTotalKnownPartsHiddenThatReachTheLimitTakeNothingAlong()
    {
        var cut = SmallSliceRule.WithTotalKnown([40, 2, 0, 3], 5);

        Assert.Equal<long?>([40L, null, 0L, null], cut.Parts);
        Assert.Empty(cut.Along);
    }

    [Fact]
    public void WithTheTotalKnownZeroIsNotTakenAlongAndTheFirstOfTwoEqualIs()
    {
        var cut = SmallSliceRule.WithTotalKnown([2, 0, 9, 9], 5);

        Assert.Equal<long?>([null, 0L, null, 9L], cut.Parts);
        Assert.Equal([2], cut.Along);
    }

    [Fact]
    public void WithTheTotalKnownAndNothingHiddenEverythingShows()
    {
        var cut = SmallSliceRule.WithTotalKnown([5, 0, 7], 5);

        Assert.Equal<long?>([5L, 0L, 7L], cut.Parts);
        Assert.Empty(cut.Along);
        Assert.Equal((long?)12, cut.Total);
    }

    [Fact]
    public void PartTakenAlongInABatchHidesFromTheDomainToo()
    {
        var cut = SmallSliceRule.OfBatches([[40, 2, 30], [10, 10, 10]], 3, 5);

        Assert.Equal<long?>([50L, null, null], cut.Parts);
        Assert.Equal([2], cut.Along);
    }

    [Fact]
    public void PartHiddenInTheDomainTakesTheNextSmallestOfTheDomainAlong()
    {
        var cut = SmallSliceRule.OfBatches([[1, 0, 0], [0, 0, 50]], 3, 5);

        Assert.Equal<long?>([null, 0L, null], cut.Parts);
        Assert.Equal([2], cut.Along);
    }

    [Fact]
    public void PartOfTheDomainHidesWhenItIsSmallInAnyBatch()
    {
        var cut = SmallSliceRule.OfBatches([[10, 2, 0], [10, 7, 0]], 3, 5);

        // The 10 of the first batch hides along with its 2, so the domain hides both parts.
        Assert.Equal<long?>([null, null, 0L], cut.Parts);
        Assert.Null(cut.Total);
    }

    [Fact]
    public void DomainLessTheBatchesShownNeverGivesBackACountHiddenInABatch()
    {
        long[][] batches = [[12, 3], [8, 6]];
        var domain = SmallSliceRule.OfBatches(batches, 2, 5);
        var cuts = batches.Select(batch => SmallSliceRule.WithTotalKnown(batch, 5)).ToArray();

        for (var part = 0; part < 2; part++)
        {
            var hiddenInABatch = cuts.Any(cut => cut.Parts[part] is null);
            Assert.True(!hiddenInABatch || domain.Parts[part] is null, $"the part {part} of the domain less the batches shown gives back a count hidden in a batch");
        }

        Assert.Equal<long?>([null, null], domain.Parts);
        Assert.Null(domain.Total);
    }

    [Fact]
    public void DomainShowsWhenEveryBatchShows()
    {
        var cut = SmallSliceRule.OfBatches([[5, 0], [6, 7]], 2, 5);

        Assert.Equal<long?>([11L, 7L], cut.Parts);
        Assert.Equal((long?)18, cut.Total);
    }

    [Fact]
    public void DomainWithNoBatchCountsZero()
    {
        var cut = SmallSliceRule.OfBatches([], 3, 5);

        Assert.Equal<long?>([0L, 0L, 0L], cut.Parts);
        Assert.Equal((long?)0, cut.Total);
    }

    [Fact]
    public void BatchOfAnotherWidthIsADefect() =>
        Assert.Throws<ArgumentException>(() => SmallSliceRule.OfBatches([[1, 2], [1]], 2, 5));

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void LimitThatIsNotPositiveIsADefect(int limit) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => SmallSliceRule.Of([1], limit));

    [Fact]
    public void NegativeCountIsADefect() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => SmallSliceRule.Of([-1], 5));
}
