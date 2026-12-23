using Core.Ingestion.Contracts.Measuring;

namespace Core.Ingestion.Tests.Measuring;

/// <summary>Which items each count told is of, seen by the four a pair of counts gives back and the five it may, in campaigns whose every item is of two people, with the limit of five.</summary>
public sealed class ToldCountsTests
{
    private const int Limit = 5;

    // The set less the rest is the decided.
    [Theory]
    [InlineData(4, true)]
    [InlineData(5, false)]
    public void RestIsNeitherDecidedNorWaiting(int decided, bool givesBack) =>
        Assert.Equal(givesBack, GivenBack(new ToldCampaign(decided, 0, decided, 60 + decided, CampaignNumbers.Rest | CampaignNumbers.Kept)));

    // The rest less the divergences still open is what nobody read.
    [Theory]
    [InlineData(4, true)]
    [InlineData(5, false)]
    public void RestTakesInTheOpenAndTheUnread(int unread, bool givesBack) =>
        Assert.Equal(givesBack, GivenBack(new ToldCampaign(0, 0, 60, 60 + unread, CampaignNumbers.Rest | CampaignNumbers.Open) { Open = 60 }));

    // The set less the resolved is the open, which stay in it while they wait.
    [Theory]
    [InlineData(4, true)]
    [InlineData(5, false)]
    public void ResolvedAreOfTheSet(int open, bool givesBack) =>
        Assert.Equal(givesBack, GivenBack(new ToldCampaign(60, 0, 60 + open, 60 + open, CampaignNumbers.Kept | CampaignNumbers.Resolved) { Open = open, Resolved = 60 }));

    // The total less the set is what was left out.
    [Theory]
    [InlineData(4, true)]
    [InlineData(5, false)]
    public void SetIsTheItemsWithoutTheOnesLeftOut(int leftOut, bool givesBack) =>
        Assert.Equal(givesBack, GivenBack(new ToldCampaign(80, 0, 80, 80, CampaignNumbers.Items | CampaignNumbers.Kept) { LeftOut = leftOut }));

    // Of 60 measured 40 diverged, and all of those were left out: the set less the 20 that agreed, which none leaves out, is the waiting.
    [Theory]
    [InlineData(4, true)]
    [InlineData(5, false)]
    public void ItemsTheTwoDecidedAlikeStayInTheSet(int waiting, bool givesBack)
    {
        var now = new ToldCampaign(60, waiting, 60, 60 + waiting, CampaignNumbers.Kept) { LeftOut = 40 };

        Assert.Equal(givesBack, GivenBack(now, new CampaignScreen(now, new MeasuredCounts(60, 40, 0, 0, 0, EveryReplicated: true))));
    }

    // The set of 43 and the 40 that diverged are 3 apart, but a resolution may leave a divergence out, so the difference counts no group.
    [Fact]
    public void ItemThatDivergedMayBeLeftOut()
    {
        var now = new ToldCampaign(40, 3, 40, 83, CampaignNumbers.Kept) { LeftOut = 40 };

        Assert.False(GivenBack(now, new CampaignScreen(now, new MeasuredCounts(40, 40, null, null, null, EveryReplicated: true))));
    }

    // The screen before already gives back the 4 nobody read.
    [Fact]
    public void GroupTheOthersAlreadyGiveBackIsNotOfTheScreen()
    {
        var now = new ToldCampaign(0, 0, 60, 64, CampaignNumbers.Twice) { Open = 60 };

        Assert.False(GivenBack(now, new CampaignScreen(now with { Told = CampaignNumbers.Rest | CampaignNumbers.Open })));
    }

    // The set of 64 is told once every item is read, so the 4 it has over the rest of before may have been left out since: in the order the items went, the difference counts no group.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ScreensAreTakenInTheOrderTheItemsWereRead(bool latestLast)
    {
        var early = new ToldCampaign(0, 4, 0, 64, CampaignNumbers.Rest);
        var late = new ToldCampaign(56, 0, 64, 64, CampaignNumbers.Kept) { Open = 8 };

        Assert.False(latestLast ? GivenBack(late, new CampaignScreen(early)) : GivenBack(early, new CampaignScreen(late)));
    }

    // Twenty items lost their text between the two, which puts the 63 before the 43 whatever was read.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ScreenOfMoreItemsComesFirst(bool latestLast)
    {
        var early = new ToldCampaign(20, 0, 40, 63, CampaignNumbers.Open) { Open = 20 };
        var late = new ToldCampaign(40, 0, 40, 43, CampaignNumbers.Kept) { Resolved = 20, LeftOut = 20 };

        Assert.False(latestLast ? GivenBack(late, new CampaignScreen(early)) : GivenBack(early, new CampaignScreen(late)));
    }

    // With nothing decided in either, the one with fewer waiting is the first: nobody had left an item out by then, and the set less the waiting is the 4 still unread.
    [Theory]
    [InlineData(4, true)]
    [InlineData(5, false)]
    public void ScreenOfFewerWaitingComesFirst(int unread, bool givesBack)
    {
        var early = new ToldCampaign(0, 0, 0, 60 + unread, CampaignNumbers.Kept);

        Assert.Equal(givesBack, GivenBack(early with { Waiting = 60, Told = CampaignNumbers.Waiting }, new CampaignScreen(early)));
    }

    [Fact]
    public void CampaignLeftWithNoItemGivesBackNothing()
    {
        var emptied = new ToldCampaign(0, 0, 0, 0, CampaignNumbers.Items);

        Assert.False(GivenBack(emptied, new CampaignScreen(emptied with { Told = CampaignNumbers.Decided })));
    }

    [Fact]
    public void ScreensNotGivenAreRefused()
    {
        var groups = new SmallGroups(everyoneTwice: true, Limit);

        Assert.Throws<ArgumentNullException>("others", () => groups.GivenBackBy(null!, new CampaignScreen(new ToldCampaign(0, 0, 0, 0))));
        Assert.Throws<ArgumentNullException>("screen", () => groups.GivenBackBy([], null!));
    }

    private static bool GivenBack(ToldCampaign last, params CampaignScreen[] others) => new SmallGroups(everyoneTwice: true, Limit).GivenBackBy(others, new CampaignScreen(last));
}
