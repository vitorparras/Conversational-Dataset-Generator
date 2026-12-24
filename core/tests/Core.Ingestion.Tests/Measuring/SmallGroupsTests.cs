using Core.Ingestion.Contracts.Measuring;

namespace Core.Ingestion.Tests.Measuring;

/// <summary>What the progress and the agreement tell beside one another, in campaigns small enough to count by hand, with the limit of five.</summary>
public sealed class SmallGroupsTests
{
    private const CampaignNumbers Everything = CampaignNumbers.Decided | CampaignNumbers.Waiting | CampaignNumbers.Twice | CampaignNumbers.Items | CampaignNumbers.Rest;

    // Every item is of two people, who read it; ten of the readings diverged, and the measured that are not decided are divergences still open.
    [Theory]
    [InlineData(20, true)]
    [InlineData(21, false)]
    [InlineData(24, false)]
    [InlineData(25, true)]
    public void DecidedShowsBesideTheMeasuredByTheDivergencesTheyLeave(int measured, bool shows)
    {
        var now = new ToldCampaign(20, 0, measured, measured);

        var told = ProgressCut.Of(now, null, [Agreement(now, measured)], new SmallGroups(everyoneTwice: true, 5));

        Assert.Equal(shows, told.HasFlag(CampaignNumbers.Decided));
    }

    // The same campaigns, the progress read first: the agreement publishes last, and hides that nobody was undecided and nothing repeated, without which the difference counts no group.
    [Theory]
    [InlineData(20, 0)]
    [InlineData(21, null)]
    [InlineData(24, null)]
    [InlineData(25, 0)]
    public void MeasuredShowsBesideTheDecidedWithoutTheOnesLeftOutWhenTheyLeaveFewDivergences(int measured, int? leftOut)
    {
        var now = new ToldCampaign(20, 0, measured, measured, CampaignNumbers.Decided);

        var told = MeasurementCut.Of(Agreement(now, measured), [new CampaignScreen(now)], new SmallGroups(everyoneTwice: true, 5));

        Assert.Equal(new MeasuredCounts(measured, 10, 0, leftOut, leftOut, EveryReplicated: false), told);
    }

    // The items read twice and not measured are the ones somebody did not decide, too few for the agreement to tell them.
    [Theory]
    [InlineData(60, true)]
    [InlineData(61, false)]
    [InlineData(64, false)]
    [InlineData(65, true)]
    public void ReadTwiceShowsBesideTheMeasuredByTheUndecidedTheyLeave(int twice, bool shows)
    {
        var now = new ToldCampaign(100, 0, twice, 200);
        var agreement = new CampaignScreen(now, new MeasuredCounts(60, 20, null, null, null, EveryReplicated: false));

        var told = ProgressCut.Of(now, null, [agreement], new SmallGroups(everyoneTwice: false, 5));

        Assert.Equal(shows, told.HasFlag(CampaignNumbers.Twice));
    }

    // 62 read twice and 40 of one reading, less 60 decided and 38 waiting, are the 4 divergences still open.
    [Fact]
    public void ReadTwiceAndSingleReadingLessDecidedAndWaitingAreTheOpenDivergences()
    {
        var now = new ToldCampaign(60, 38, 62, 202, Everything);

        Assert.True(new SmallGroups(everyoneTwice: false, 5).GivenBackBy([new CampaignScreen(now)], OfOneReading(now)));
    }

    [Fact]
    public void ProgressReadLastHidesOneOfTheFourNumbers()
    {
        var now = new ToldCampaign(60, 38, 62, 202);

        var told = ProgressCut.Of(now, null, [OfOneReading(now)], new SmallGroups(everyoneTwice: false, 5));

        Assert.Equal(CampaignNumbers.Decided | CampaignNumbers.Twice | CampaignNumbers.Items, told);
    }

    // Of four, two read twice when the progress told, and three measured after it: the one read since is given back only beside nobody undecided and nothing repeated.
    [Fact]
    public void MeasuredAFewAwayFromTheProgressBeforeHidesTheOnesLeftOut()
    {
        var whole = new MeasuredCounts(3, 0, 0, 0, 0, EveryReplicated: true);

        var told = MeasurementCut.Of(new CampaignScreen(new ToldCampaign(3, 0, 3, 4), whole), [new CampaignScreen(new ToldCampaign(2, 0, 2, 4, Everything))], new SmallGroups(everyoneTwice: true, 2));

        Assert.Equal(whole with { Undecided = null, Replicated = null }, told);
    }

    [Fact]
    public void MeasurementMadeLastHidesTheSingleReadingAndKeepsTheMeasured()
    {
        var now = new ToldCampaign(60, 38, 62, 202, Everything);

        var told = MeasurementCut.Of(OfOneReading(now), [new CampaignScreen(now)], new SmallGroups(everyoneTwice: false, 5));

        Assert.Equal(new MeasuredCounts(62, 10, null, 0, 0, EveryReplicated: false), told);
    }

    // The read are 62 + 40 + 10, and less 75 decided and 33 waiting they are the 4 open: hiding the 40 or the 10 is enough.
    [Fact]
    public void MeasurementHidesTheSingleReadingBeforeTheUndecidedAndTheRepeated()
    {
        var now = new ToldCampaign(75, 33, 72, 202, CampaignNumbers.Decided | CampaignNumbers.Waiting | CampaignNumbers.Items);
        var whole = new MeasuredCounts(62, 10, 40, 10, 0, EveryReplicated: false);

        var told = MeasurementCut.Of(new CampaignScreen(now, whole), [new CampaignScreen(now)], new SmallGroups(everyoneTwice: false, 5));

        Assert.Equal(whole with { SingleReading = null }, told);
    }

    [Fact]
    public void ProgressWithFewDecidedHidesTheSmallerOfTheWaitingAndTheRestToo()
    {
        var told = ProgressCut.Of(new ToldCampaign(3, 40, 50, 200), null, [], new SmallGroups(everyoneTwice: true, 5));

        Assert.Equal(CampaignNumbers.Rest | CampaignNumbers.Twice | CampaignNumbers.Items, told);
    }

    // The decided include the items of one person, so 60 of them and 62 measured are 2 apart and count no item at all.
    [Fact]
    public void DifferenceThatCountsNoItemHidesNothing()
    {
        var now = new ToldCampaign(60, 0, 62, 202, CampaignNumbers.Decided);
        var agreement = new CampaignScreen(now, new MeasuredCounts(62, 30, null, 0, 0, EveryReplicated: false));

        Assert.Equal(agreement.Measured, MeasurementCut.Of(agreement, [new CampaignScreen(now)], new SmallGroups(everyoneTwice: false, 5)));
    }

    // 161 decided, less 129 of one reading, less the 20 read twice and the 9 waiting of the reading before: 3 items nobody had read then, which two people read since.
    [Fact]
    public void TwoReadingsAndAMeasurementTogetherGiveBackWhatNoTwoOfThemDo()
    {
        var before = new CampaignScreen(new ToldCampaign(110, 9, 20, 161, CampaignNumbers.Twice | CampaignNumbers.Waiting));
        var now = new CampaignScreen(new ToldCampaign(161, 0, 32, 161, CampaignNumbers.Decided));
        var agreement = new CampaignScreen(now.At, new MeasuredCounts(32, 8, 129, 0, 0, EveryReplicated: false));
        var groups = new SmallGroups(everyoneTwice: false, 5);

        Assert.True(groups.GivenBackBy([before, now], agreement));
        Assert.False(groups.GivenBackBy([before], now));
        Assert.False(groups.GivenBackBy([before], agreement));
        Assert.False(groups.GivenBackBy([now], agreement));
    }

    // Of 68, 47 of one reading and 8 measured; 11 were undecided the time before, and how many are now is hidden, for it moved too little. The 21 read twice, less the 8 and the 11, are the 2 it moved by.
    // The agreement alone gives 2 as well, but of the items undecided, repeated or not read yet.
    [Fact]
    public void ReadTwiceOfTheSameCountsAsTheMeasurementGivesBackWhatItHidOfTheUndecided()
    {
        var before = new CampaignScreen(new ToldCampaign(30, 20, 16, 68), new MeasuredCounts(5, 5, 38, 11, 0, EveryReplicated: false));
        var last = new CampaignScreen(new ToldCampaign(45, 10, 21, 68), new MeasuredCounts(8, 8, 47, null, null, EveryReplicated: false));
        var groups = new SmallGroups(everyoneTwice: false, 3);

        Assert.False(groups.GivenBackBy([before], last));
        Assert.True(groups.GivenBackBy([before, last], new CampaignScreen(last.At with { Told = CampaignNumbers.Twice | CampaignNumbers.Items })));
    }

    // Of 217, 138 of one reading, 50 read twice and 31 neither decided nor waiting are 2 too many: the divergences still open. The measurements told of 2 more, 32 less 30, but not that nobody had resolved them.
    [Fact]
    public void SameItemsTheMeasurementsGiveBackAreAnotherGroupOnceTheirDivergencesAreKnownToBeOpen()
    {
        var before = new ToldCampaign(175, 6, 47, 217, Everything);
        var now = new ToldCampaign(180, 6, 50, 217);
        CampaignScreen[] agreement = [new(before, new MeasuredCounts(47, 30, 134, 0, 0, EveryReplicated: false)), new(now, new MeasuredCounts(50, 32, 138, 0, 0, EveryReplicated: false))];
        var groups = new SmallGroups(everyoneTwice: false, 3);

        Assert.True(groups.GivenBackBy([new CampaignScreen(before), .. agreement], new CampaignScreen(now with { Told = Everything })));
        Assert.False(groups.GivenBackBy([new CampaignScreen(before), .. agreement], new CampaignScreen(now with { Told = ProgressCut.Of(now, before, agreement, groups) })));
    }

    // Of 291, 61 read twice, 163 of one reading and 73 neither decided nor waiting were 6 divergences open; 63, 166 and 69 are 7. The measurements told of 1 more, 40 less 39, but not that nobody had resolved it.
    [Fact]
    public void SameItemTheMeasurementsGiveBackIsAnotherGroupOnceItIsWhatTheOpenDivergencesGrewBy()
    {
        var before = new ToldCampaign(216, 2, 61, 291, Everything);
        var now = new ToldCampaign(220, 2, 63, 291);
        CampaignScreen[] agreement = [new(before, new MeasuredCounts(61, 39, 163, 0, 0, EveryReplicated: false)), new(now, new MeasuredCounts(63, 40, 166, 0, 0, EveryReplicated: false))];
        var groups = new SmallGroups(everyoneTwice: false, 2);

        Assert.True(groups.GivenBackBy([new CampaignScreen(before), .. agreement], new CampaignScreen(now with { Told = Everything })));
        Assert.False(groups.GivenBackBy([new CampaignScreen(before), .. agreement], new CampaignScreen(now with { Told = ProgressCut.Of(now, before, agreement, groups) })));
    }

    // Of 43, 39 measured leave 4 not read by two. The progress read right after says the same: the 4 stay as they were, and a count that did not change gives nothing back.
    [Fact]
    public void ProgressThatSaysWhatTheMeasurementSaidGivesNothingBack()
    {
        var now = new ToldCampaign(38, 1, 39, 43);
        CampaignScreen agreement = new(now, new MeasuredCounts(39, 21, null, 0, 0, EveryReplicated: false));

        Assert.False(new SmallGroups(everyoneTwice: true, 5).GivenBackBy([agreement], new CampaignScreen(now with { Told = CampaignNumbers.Twice | CampaignNumbers.Items })));
    }

    // One more measured, and as many alike as before: the measurements say that the last item diverged. The progress alone gives back no more than that; put beside the one before it, it says what the same
    // item went from.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SameItemTheMeasurementsGiveBackIsAnotherGroupOnceItIsWhatLeftACount(bool readBefore)
    {
        var before = new ToldCampaign(15, 21, 18, 54);
        var now = new ToldCampaign(16, 21, 19, 54);
        CampaignScreen[] agreement = [new(before, new MeasuredCounts(18, 10, 21, 0, 0, EveryReplicated: false)), new(now, new MeasuredCounts(19, 10, 21, 0, 0, EveryReplicated: false))];
        CampaignScreen[] progress = readBefore ? [new(before with { Told = Everything })] : [];

        Assert.Equal(readBefore, new SmallGroups(everyoneTwice: true, 3).GivenBackBy([.. progress, .. agreement], new CampaignScreen(now with { Told = Everything })));
    }

    // The progress told now came after the measurement of the same counts: the order in which it would give a small group back is not one of those it may have come in.
    [Fact]
    public void ScreenThatTellsNowIsWeighedOnlyAsTheLastOfItsCounts()
    {
        var before = new ToldCampaign(13, 16, 17, 53);
        var now = new ToldCampaign(13, 15, 18, 53);
        CampaignScreen[] agreement = [new(before, new MeasuredCounts(17, 12, 16, 0, 0, EveryReplicated: false)), new(now, new MeasuredCounts(18, 13, 15, 0, 0, EveryReplicated: false))];

        Assert.False(new SmallGroups(everyoneTwice: true, 5).GivenBackBy(agreement, new CampaignScreen(now with { Told = Everything })));
    }

    // Of 133, 75 of one reading, 20 repeated and 15 measured leave 23: with 22 missing, 1 was measured and read by nobody else since. The progress and the opinions came after the measurement, on the same
    // counts, and whoever weighs them may not know it.
    [Theory]
    [InlineData(0, 1, 2, 3)]
    [InlineData(1, 0, 2, 3)]
    [InlineData(1, 2, 0, 3)]
    [InlineData(1, 2, 3, 0)]
    public void ScreensOfTheSameCountsAreWeighedInEveryOrderTheyMayHaveCome(params int[] order)
    {
        var now = new ToldCampaign(111, 0, 36, 133) { Resolved = 10, LeftOut = 15 };
        CampaignScreen[] told =
        [
            new(now with { Told = CampaignNumbers.Decided | CampaignNumbers.Waiting | CampaignNumbers.Items | CampaignNumbers.Rest }),
            new(new ToldCampaign(104, 0, 34, 133), new MeasuredCounts(14, 8, 70, 0, 20, EveryReplicated: false)),
            new(now, new MeasuredCounts(15, 8, 75, null, null, EveryReplicated: false)),
            new(now with { Told = CampaignNumbers.Open }),
        ];
        var opinion = now with { Told = CampaignNumbers.Missing | CampaignNumbers.Open | CampaignNumbers.LeftOut };

        Assert.Equal(OpinionCut.Most, OpinionCut.Of(opinion, [.. order.Select(at => told[at])], new SmallGroups(everyoneTwice: false, 3)));
    }

    // Of 100, 60 measured and 37 of one reading leave 3 nobody read: the agreement and the total say so by themselves, and the read twice add nothing to it.
    [Fact]
    public void WhatTheAgreementAndTheTotalGiveBackHidesNothingOfTheProgress()
    {
        var now = new ToldCampaign(100, 0, 60, 100, CampaignNumbers.Twice | CampaignNumbers.Items);
        var agreement = new CampaignScreen(now, new MeasuredCounts(60, 20, 37, 0, 0, EveryReplicated: false));

        Assert.False(new SmallGroups(everyoneTwice: false, 5).GivenBackBy([agreement], new CampaignScreen(now)));
    }

    // Sixty read twice in the progress and fewer in the agreement, with nobody undecided: no group explains what is missing, which is told all the same.
    [Theory]
    [InlineData(55, false)]
    [InlineData(56, true)]
    public void CountsThatDoNotMatchAreHiddenByHowFewTheyAreApart(int measured, bool givesBack)
    {
        var now = new ToldCampaign(100, 0, 60, 200, CampaignNumbers.Twice | CampaignNumbers.Items);
        var agreement = new CampaignScreen(now, new MeasuredCounts(measured, 20, null, 0, 0, EveryReplicated: false));

        Assert.Equal(givesBack, new SmallGroups(everyoneTwice: false, 5).GivenBackBy([agreement], new CampaignScreen(now)));
    }

    // No item leaves a campaign on its way, so no group explains two totals: only how few they are apart hides them.
    [Theory]
    [InlineData(200, false)]
    [InlineData(204, true)]
    [InlineData(205, false)]
    public void TotalsThatNoGroupExplainsAreHiddenByHowFewTheyAreApart(int before, bool givesBack)
    {
        var now = new ToldCampaign(100, 0, 60, 200, CampaignNumbers.Items);

        Assert.Equal(givesBack, new SmallGroups(everyoneTwice: false, 5).GivenBackBy([new CampaignScreen(now with { Items = before })], new CampaignScreen(now)));
    }

    [Fact]
    public void CampaignOfFewItemsTellsItsZerosAlone()
    {
        var few = new ToldCampaign(0, 0, 0, 3);

        Assert.Equal(CampaignNumbers.Decided | CampaignNumbers.Waiting | CampaignNumbers.Twice, ProgressCut.Of(few, null, [], new SmallGroups(everyoneTwice: true, 5)));
    }

    [Fact]
    public void LimitBelowOneIsRefused() => Assert.Throws<ArgumentOutOfRangeException>(() => new SmallGroups(everyoneTwice: true, 0));

    private static CampaignScreen Agreement(ToldCampaign now, int measured) =>
        new(now, new MeasuredCounts(measured, 10, 0, 0, 0, EveryReplicated: false));

    private static CampaignScreen OfOneReading(ToldCampaign now) => new(now, new MeasuredCounts(62, 10, 40, 0, 0, EveryReplicated: false));
}
