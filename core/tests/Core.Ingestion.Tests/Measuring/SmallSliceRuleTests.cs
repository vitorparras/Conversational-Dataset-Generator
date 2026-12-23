using System.Globalization;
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

    [Fact]
    public void WithTheTotalKnownTheHiddenPartTakesTheNextSmallestAlong()
    {
        var cut = SmallSliceRule.WithTotalKnown([40, 2, 30], 5);

        Assert.Equal<long?>([40L, null, null], cut.Parts);
        Assert.Null(cut.Total);
    }

    [Fact]
    public void WithTheTotalKnownPartsHiddenThatReachTheLimitTakeNothingAlong()
    {
        var cut = SmallSliceRule.WithTotalKnown([40, 2, 0, 3], 5);

        Assert.Equal<long?>([40L, null, 0L, null], cut.Parts);
    }

    [Fact]
    public void WithTheTotalKnownZeroIsNotTakenAlongAndTwoEqualAreTakenTogether()
    {
        var cut = SmallSliceRule.WithTotalKnown([2, 0, 9, 9], 5);

        Assert.Equal<long?>([null, 0L, null, null], cut.Parts);
    }

    // Two parts of four, the most that a small one can be, add up to eight: nothing else but four and four does, so the five hides as well.
    [Fact]
    public void PartsHiddenThatOnlyOneSplitAddsUpToTakeTheNextAlong()
    {
        var cut = SmallSliceRule.WithTotalKnown([5, 4, 4], 5);

        Assert.Equal<long?>([null, null, null], cut.Parts);
    }

    // Every table of three parts up to eight: whoever knows the total and the rule cannot tell any part hidden.
    [Theory]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void WithTheTotalKnownAndReachingTheLimitNoHiddenPartHasOneAnswer(int limit)
    {
        long[] counts = [.. Enumerable.Range(0, 9)];
        var tables = from first in counts from second in counts from third in counts where first + second + third >= limit select (long[])[first, second, third];

        var seenAlike = tables.GroupBy(table => $"{table.Sum()}: {string.Join(' ', SmallSliceRule.WithTotalKnown(table, limit).Parts.Select(part => part?.ToString(CultureInfo.InvariantCulture) ?? "?"))}");

        Assert.All(seenAlike, alike => Assert.All(Enumerable.Range(0, 3), part =>
            Assert.True(alike.Select(table => table[part]).Distinct().Skip(1).Any() || SmallSliceRule.WithTotalKnown(alike.First(), limit).Parts[part] is not null, alike.Key)));
    }

    [Fact]
    public void WithTheTotalKnownAndNothingHiddenEverythingShows()
    {
        var cut = SmallSliceRule.WithTotalKnown([5, 0, 7], 5);

        Assert.Equal<long?>([5L, 0L, 7L], cut.Parts);
        Assert.Equal((long?)12, cut.Total);
    }

    [Fact]
    public void PartTakenAlongInABatchHidesFromTheDomainToo()
    {
        var cut = SmallSliceRule.OfBatches([[40, 2, 30], [10, 10, 10]], 3, 5);

        Assert.Equal<long?>([50L, null, null], cut.Parts);
    }

    [Fact]
    public void PartHiddenInTheDomainTakesTheNextSmallestOfTheDomainAlong()
    {
        var cut = SmallSliceRule.OfBatches([[1, 0, 0], [0, 0, 50]], 3, 5);

        Assert.Equal<long?>([null, 0L, null], cut.Parts);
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
