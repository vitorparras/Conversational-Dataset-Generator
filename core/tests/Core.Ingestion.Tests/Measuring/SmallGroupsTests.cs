using Core.Ingestion.Contracts.Measuring;

namespace Core.Ingestion.Tests.Measuring;

/// <summary>What the progress and the agreement tell beside one another, in campaigns small enough to count by hand, with the limit of five.</summary>
public sealed class SmallGroupsTests
{
    private const CampaignNumbers Everything = CampaignNumbers.Decided | CampaignNumbers.Waiting | CampaignNumbers.Twice | CampaignNumbers.Items | CampaignNumbers.Rest;
    private const CampaignNumbers TotalAndRead = CampaignNumbers.Items | CampaignNumbers.Decided | CampaignNumbers.Twice;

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

    // Of 60 read by two, the agreement tells the 4 that diverged: less 56 decided, they are all still open; with one resolved, 3 are; with all of them, none is.
    [Theory]
    [InlineData(56, false)]
    [InlineData(57, false)]
    [InlineData(60, true)]
    public void DecidedDoNotTellThatTheFewDivergencesOfTheAgreementAreStillOpen(int decided, bool shows)
    {
        var now = new ToldCampaign(decided, 0, 60, 60);
        var agreement = new CampaignScreen(now, new MeasuredCounts(60, 4, 0, 0, 0, EveryReplicated: false));

        var told = ProgressCut.Of(now, null, [agreement], new SmallGroups(everyoneTwice: true, 5));

        Assert.Equal(shows, told.HasFlag(CampaignNumbers.Decided));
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

    // Of five, two read twice when the progress told, and three measured after it: the one read since is given back only beside nobody undecided and nothing repeated. Of four, the total less the three
    // measured is one item, and nothing is told.
    [Theory]
    [InlineData(5, true)]
    [InlineData(4, false)]
    public void MeasuredAFewAwayFromTheProgressBeforeHidesTheOnesLeftOut(int items, bool shows)
    {
        var whole = new MeasuredCounts(3, 0, 0, 0, 0, EveryReplicated: true);

        var told = MeasurementCut.Of(new CampaignScreen(new ToldCampaign(3, 0, 3, items), whole), [new CampaignScreen(new ToldCampaign(2, 0, 2, items, Everything))], new SmallGroups(everyoneTwice: true, 2));

        Assert.Equal(shows ? whole with { Undecided = null, Replicated = null } : null, told);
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

    // The 10 read twice are the 10 that diverged: the measured beyond them did not, and were emptied before the total was told, which a measurement still counts. No way is left to be theirs.
    [Theory]
    [InlineData(10, false)]
    [InlineData(13, true)]
    [InlineData(14, true)]
    [InlineData(15, false)]
    public void FewLeftOverThatNoWayExplainsAreGivenBack(int measured, bool given)
    {
        var now = new ToldCampaign(50, 0, 10, 100, CampaignNumbers.Twice | CampaignNumbers.Items);
        var agreement = new CampaignScreen(now, new MeasuredCounts(measured, 10, null, null, null, EveryReplicated: false));

        Assert.Equal(given, new SmallGroups(everyoneTwice: false, 5).GivenBackBy([new CampaignScreen(now)], agreement));
    }

    // The 3 measured beyond the 10 read twice were left over by the screens before, so the last one, which says no more of them, hides nothing for their sake.
    [Fact]
    public void FewTheScreensBeforeAlreadyLeftOverAreNotGivenBackAgain()
    {
        var now = new ToldCampaign(50, 0, 10, 100, CampaignNumbers.Twice | CampaignNumbers.Items);
        var agreement = new CampaignScreen(now, new MeasuredCounts(13, 10, null, null, null, EveryReplicated: false));
        var before = new CampaignScreen(now with { Decided = 51 });

        Assert.False(new SmallGroups(everyoneTwice: false, 5).GivenBackBy([agreement, before], new CampaignScreen(now with { Decided = 52 })));
    }

    // The agreement tells 60 measured and 2 undecided. The 62 read twice give the same 2 back; the 64 give 2 as well, the repeated, which the agreement does not tell.
    [Theory]
    [InlineData(62, false)]
    [InlineData(64, true)]
    public void SmallGroupIsKnownAlreadyOnlyWhenItIsTheSame(int twice, bool given)
    {
        var now = new ToldCampaign(100, 0, twice, 200, CampaignNumbers.Twice);
        var agreement = new CampaignScreen(now, new MeasuredCounts(60, 20, null, 2, null, EveryReplicated: false));

        Assert.Equal(given, new SmallGroups(everyoneTwice: false, 5).GivenBackBy([agreement], new CampaignScreen(now)));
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

    // Of 133, 75 of one reading, 20 repeated and 15 measured leave 23: with 22 missing, 1 is a repeated one two people read since the measurement. The progress and the opinions came after the measurement, on the same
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

    // The six left out are of the resolved of an opinion that counts them there; the others of these chose a reading that decided.
    [Theory]
    [InlineData(10, true)]
    [InlineData(11, false)]
    public void OpinionsAreWeighedEachByWhereItCountsTheChosenThatDidNotDecide(int resolved, bool givesBack)
    {
        var now = new ToldCampaign(60, 0, 60, 60);
        var before = new CampaignScreen(now with { Told = CampaignNumbers.Resolved | CampaignNumbers.LeftOut, Resolved = resolved });
        var last = new CampaignScreen(now with { Told = CampaignNumbers.LeftOut, LeftOut = 6, LeavesChosenOut = true });

        Assert.Equal(givesBack, new SmallGroups(everyoneTwice: true, 5).GivenBackBy([before], last));
    }

    // All thirty were read apart, ten of them decided by both. The seven left out may be of the other twenty, whose resolution itself did not decide, so they do not give three of the ten.
    [Theory]
    [InlineData(7, false)]
    [InlineData(27, true)]
    public void OpinionWithoutTheMarkLeavesOutTheUndecidedThatNoReadingWasChosenFor(int leftOut, bool givesBack)
    {
        var open = new ToldCampaign(0, 0, 30, 30) { Told = CampaignNumbers.Items | CampaignNumbers.Open, Open = 30 };
        CampaignScreen[] before = [new(open), new(open, new MeasuredCounts(10, 10, 0, 20, 0, EveryReplicated: false))];
        var last = new CampaignScreen(new ToldCampaign(30, 0, 30, 30) { Told = CampaignNumbers.LeftOut, LeftOut = leftOut });

        Assert.Equal(givesBack, new SmallGroups(everyoneTwice: true, 5).GivenBackBy(before, last));
    }

    // Of 100, 60 measured and 37 of one reading leave 3 nobody read. Without the total no sum gives them, so the decided, the waiting and the read twice stay; the rest are the 3 themselves.
    [Fact]
    public void WhatTheAgreementAndTheTotalGiveBackHidesOnlyTheTotalOfTheProgress()
    {
        var now = new ToldCampaign(97, 0, 60, 100);
        var agreement = new CampaignScreen(now, new MeasuredCounts(60, 20, 37, 0, 0, EveryReplicated: false));
        var groups = new SmallGroups(everyoneTwice: false, 5);

        Assert.True(groups.GivenBackBy([agreement], new CampaignScreen(now with { Told = CampaignNumbers.Items })));
        Assert.Equal(CampaignNumbers.Decided | CampaignNumbers.Waiting | CampaignNumbers.Twice, ProgressCut.Of(now, null, [agreement], groups));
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

    // Two totals apart by fewer than the limit say how many items were emptied between them.
    [Theory]
    [InlineData(200, false)]
    [InlineData(204, true)]
    [InlineData(205, false)]
    public void TotalsThatFellByAFewGiveBackHowManyWereEmptied(int before, bool givesBack)
    {
        var now = new ToldCampaign(100, 0, 60, 200, CampaignNumbers.Items);

        Assert.Equal(givesBack, new SmallGroups(everyoneTwice: false, 5).GivenBackBy([new CampaignScreen(now with { Items = before })], new CampaignScreen(now)));
    }

    // 20 of 281 were emptied: what is left to decide is the difference to the total of now, and not to the one of before.
    [Theory]
    [InlineData(260, true)]
    [InlineData(252, true)]
    [InlineData(251, false)]
    [InlineData(261, false)]
    public void DecidedAreWeighedAgainstTheTotalLeftAfterItemsWereEmptied(int decided, bool givesBack)
    {
        var before = new CampaignScreen(new ToldCampaign(200, 0, 100, 281, CampaignNumbers.Items));
        var after = new CampaignScreen(new ToldCampaign(decided, 0, 100, 261, CampaignNumbers.Items | CampaignNumbers.Decided));

        Assert.Equal(givesBack, new SmallGroups(everyoneTwice: false, 10).GivenBackBy([before], after));
    }

    // 23 measured were emptied before the first total, and the counts do not match. Of the 80, 17 were emptied since, and of the 43 that diverged 27 at most are left: 16 of the 17, which leave 1.
    // Which counts are set aside for not matching is not to depend on the order the ways of the items are listed in.
    [Fact]
    public void CountsThatDoNotMatchStillGiveBackTheOneTheyLeave()
    {
        var before = new CampaignScreen(new ToldCampaign(24, 16, 44, 80, TotalAndRead));
        var after = new CampaignScreen(new ToldCampaign(7, 16, 27, 63, TotalAndRead));
        var agreement = new CampaignScreen(after.At with { Told = CampaignNumbers.None }, new MeasuredCounts(50, 43, 16, 0, 17, EveryReplicated: false));

        Assert.True(new SmallGroups(everyoneTwice: true, 5).GivenBackBy([before, agreement], after));
    }

    // Of the 92, two people read 52 at first and all of them, 42 and 50, in the end, when 50 were emptied: some were read and emptied between the two screens, and nothing small is left.
    [Fact]
    public void ItemReadAndEmptiedBetweenTwoScreensLeavesNoSmallGroup()
    {
        var before = new CampaignScreen(new ToldCampaign(37, 18, 52, 92, TotalAndRead));
        var after = new CampaignScreen(new ToldCampaign(5, 0, 42, 42, TotalAndRead));
        var agreement = new CampaignScreen(after.At with { Told = CampaignNumbers.None }, new MeasuredCounts(42, 33, 0, 0, 50, EveryReplicated: false));

        Assert.False(new SmallGroups(everyoneTwice: true, 5).GivenBackBy([before, after], agreement));
    }

    // Of 100, 60 measured and 20 of one reading leave 20 nobody had read, and later 17 are left: 3 read since. The screen of when they were 101 told nothing, so nobody knows by it that one was emptied.
    [Theory]
    [InlineData(17, true)]
    [InlineData(15, false)]
    public void ScreenThatToldNothingDoesNotKeepASmallGroupFromBeingFound(int left, bool found)
    {
        var silent = new CampaignScreen(new ToldCampaign(39, 20, 39, 101));
        var before = new CampaignScreen(new ToldCampaign(40, 20, 40, 100, CampaignNumbers.Items));
        var agreement = new CampaignScreen(new ToldCampaign(60, 20, 60, 100), new MeasuredCounts(60, 0, 20, 0, 0, EveryReplicated: false));
        var after = new CampaignScreen(new ToldCampaign(80 - left, 20, 80 - left, 100, CampaignNumbers.Items | CampaignNumbers.Rest | CampaignNumbers.Open));
        var groups = new SmallGroups(everyoneTwice: true, 5);

        Assert.Equal(found, groups.GivenBackBy([before, agreement], after));
        Assert.Equal(found, groups.GivenBackBy([before, agreement, silent], after));
    }

    // Everyone is of two people, and the agreement counts 5 of one reading when nothing is missing any more: they were emptied, and are of the ones missing before. Of 6 missing, that leaves 1.
    // The screen of when there was one more item told nothing: if it counted, some of the 5 might have been emptied before the 6 were told, and nothing would be found.
    [Theory]
    [InlineData(6, true)]
    [InlineData(9, true)]
    [InlineData(10, false)]
    public void FallSinceAScreenThatToldNothingDoesNotKeepASmallGroupFromBeingFound(int missing, bool found)
    {
        var read = 20 + missing - 5;
        var silent = new CampaignScreen(new ToldCampaign(20, missing + 1, 20, 21 + missing));
        var before = new CampaignScreen(new ToldCampaign(20, missing, 20, 20 + missing, CampaignNumbers.Missing));
        var after = new CampaignScreen(new ToldCampaign(read, 0, read, read, CampaignNumbers.Missing));
        var agreement = new CampaignScreen(after.At with { Told = CampaignNumbers.None }, new MeasuredCounts(read, 0, 5, 0, 0, EveryReplicated: false));

        Assert.Equal(found, new SmallGroups(everyoneTwice: true, 5).GivenBackBy([silent, before, after], agreement));
    }

    // 60 measured of 101, a total no screen told, and later 62 decided of 100: whoever reads them knows of no item emptied, and takes 62 less 60 for the 2 read since.
    [Theory]
    [InlineData(62, true)]
    [InlineData(65, false)]
    public void TotalThatFellUntoldDoesNotKeepASmallGroupFromBeingFound(int decided, bool found)
    {
        var agreement = Agreement(new ToldCampaign(60, 0, 60, 101), measured: 60) with { Measured = new MeasuredCounts(60, 0, 0, 0, 0, EveryReplicated: false) };
        var after = new CampaignScreen(new ToldCampaign(decided, 0, decided, 100, TotalAndRead));

        Assert.Equal(found, new SmallGroups(everyoneTwice: true, 5).GivenBackBy([agreement], after));
    }

    // The same 62 and 60, once the progress says that the total had already been larger: some of the 60 may have been emptied, and the 2 are no longer known. A larger total that no reading said was
    // larger changes nothing, and neither does the notice when the total of the reading before is there to say that nothing was emptied since the 60.
    [Theory]
    [InlineData(0, false, false, true)]
    [InlineData(110, false, false, false)]
    [InlineData(100, false, false, true)]
    [InlineData(110, true, false, false)]
    [InlineData(110, true, true, true)]
    public void FallTheProgressSaysIsWeighed(int highest, bool fallen, bool withTheTotalBefore, bool found)
    {
        var agreement = Agreement(new ToldCampaign(60, 0, 60, 100), measured: 60) with { Measured = new MeasuredCounts(60, 0, 0, 0, 0, EveryReplicated: false) };
        var before = new CampaignScreen(new ToldCampaign(60, 0, 60, 100, CampaignNumbers.Items));
        var after = new CampaignScreen(new ToldCampaign(62, 0, 62, 100, TotalAndRead) { Highest = highest, Fallen = fallen });

        Assert.Equal(found, new SmallGroups(everyoneTwice: true, 5).GivenBackBy(withTheTotalBefore ? [before, agreement] : [agreement], after));
    }

    // The one item somebody waited for lost its text, and the limit rose since it was told: a campaign with nothing left has no group to give back.
    [Fact]
    public void CampaignLeftWithNothingGivesNoGroupBack()
    {
        var before = new CampaignScreen(new ToldCampaign(0, 1, 0, 1, CampaignNumbers.Waiting));

        Assert.False(new SmallGroups(everyoneTwice: false, 5).GivenBackBy([before], new CampaignScreen(new ToldCampaign(0, 0, 0, 0, CampaignNumbers.Items))));
    }

    // 20 of the 48 measured were emptied: the campaign counts them no more, and the two screens still agree.
    [Fact]
    public void MeasurementStillCountsTheItemsEmptied()
    {
        var before = new CampaignScreen(new ToldCampaign(48, 0, 48, 60, CampaignNumbers.Items | CampaignNumbers.Twice));
        var after = new CampaignScreen(new ToldCampaign(28, 0, 28, 40, CampaignNumbers.Items | CampaignNumbers.Twice));
        var measured = new CampaignScreen(new ToldCampaign(28, 0, 28, 40), new MeasuredCounts(48, 20, 0, 0, 0, EveryReplicated: false));

        Assert.False(new SmallGroups(everyoneTwice: true, 10).GivenBackBy([before, after], measured));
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
