using Core.Ingestion.Contracts.Measuring;

namespace Core.Ingestion.Tests.Measuring;

/// <summary>What an opinion holds back beside what the other screens told, with the limit of five, in a campaign whose every item is of two people.</summary>
public sealed class OpinionCutTests
{
    private const CampaignNumbers All = CampaignNumbers.Missing | CampaignNumbers.Open | CampaignNumbers.Resolved | CampaignNumbers.Kept | CampaignNumbers.LeftOut;

    // Nothing left to read or to resolve: 90 decided, 20 of them resolved and 10 left out.
    private static readonly ToldCampaign Ready = new(90, 0, 90, 90, All) { Resolved = 20, LeftOut = 10 };

    [Fact]
    public void NothingIsHeldWithNoOtherScreen() => Assert.Equal(0, Held(Ready));

    // Of the 23 that diverged, told by the agreement over the same 90, the 20 resolved leave the 3 whose resolution left the item out.
    [Fact]
    public void ResolvedAreHeldFirstWithTheItemsOfTheSet()
    {
        var held = Held(Ready, new CampaignScreen(Ready with { Told = CampaignNumbers.None }, new MeasuredCounts(90, 23, 0, 0, 0, EveryReplicated: false)));

        Assert.Equal(1, held);
        Assert.Equal(CampaignNumbers.Missing | CampaignNumbers.Open | CampaignNumbers.LeftOut, OpinionCut.Holding(Ready, held).Told);
    }

    // Of 230, the 157 that miss a reading leave the 73 read by two, and the 72 measured of them the one somebody did not decide.
    [Fact]
    public void PendingAreHeldLast()
    {
        var opinion = new ToldCampaign(66, 18, 73, 230, CampaignNumbers.Missing | CampaignNumbers.Open | CampaignNumbers.LeftOut) { Open = 7, Resolved = 6 };

        var held = Held(
            opinion,
            new CampaignScreen(opinion with { Told = CampaignNumbers.Items }),
            new CampaignScreen(opinion with { Told = CampaignNumbers.None }, new MeasuredCounts(72, 13, 18, null, null, EveryReplicated: false)));

        Assert.Equal(OpinionCut.Most, held);
    }

    [Theory]
    [InlineData(0, CampaignNumbers.Missing | CampaignNumbers.Open | CampaignNumbers.Resolved | CampaignNumbers.Kept | CampaignNumbers.LeftOut)]
    [InlineData(1, CampaignNumbers.Missing | CampaignNumbers.Open | CampaignNumbers.LeftOut)]
    [InlineData(2, CampaignNumbers.Missing | CampaignNumbers.Open)]
    [InlineData(OpinionCut.Most, CampaignNumbers.None)]
    public void EachStepHoldsBackTheOnesBeforeItToo(int held, CampaignNumbers told) =>
        Assert.Equal(told, OpinionCut.Holding(new ToldCampaign(80, 10, 94, 110, All) { Open = 14, Resolved = 20, LeftOut = 12 }, held).Told);

    [Fact]
    public void ZeroOfAnAnswerIsNeverHeld() =>
        Assert.Equal(CampaignNumbers.Missing | CampaignNumbers.Open | CampaignNumbers.LeftOut, OpinionCut.Holding(Ready with { LeftOut = 0 }, OpinionCut.Most).Told);

    // The 7 still open are the whole rest, so every reading was made: that is an answer, and only how many are open is held.
    [Fact]
    public void ReadingsAllMadeAreSaidWithTheOpenHeld() =>
        Assert.Equal(CampaignNumbers.Missing, OpinionCut.Holding(new ToldCampaign(83, 0, 90, 90, All) { Open = 7, LeftOut = 10 }, OpinionCut.Most).Told);

    // 10 left out of 101 items, a total the opinion held back; then 1 item is emptied, and the next opinion tells how many are left out of 100. No screen told the fall, so 12 less 10 are the 2 since.
    [Theory]
    [InlineData(12, 2)]
    [InlineData(15, 0)]
    public void LeftOutAreHeldWhenAFewMoreThanBeforeATotalThatFellUntold(int leftOut, int held)
    {
        var before = new CampaignScreen(new ToldCampaign(60, 0, 60, 101, CampaignNumbers.LeftOut) { LeftOut = 10 });
        var after = new ToldCampaign(50 + leftOut, 0, 50 + leftOut, 100, All) { LeftOut = leftOut };

        Assert.Equal(held, Held(after, before));
    }

    [Fact]
    public void CountsNotGivenAreRefused()
    {
        var groups = new SmallGroups(everyoneTwice: true, 5);

        Assert.Throws<ArgumentNullException>("opinion", () => OpinionCut.Of(null!, [], groups));
        Assert.Throws<ArgumentNullException>("others", () => OpinionCut.Of(Ready, null!, groups));
        Assert.Throws<ArgumentNullException>("groups", () => OpinionCut.Of(Ready, [], null!));
        Assert.Throws<ArgumentNullException>("opinion", () => OpinionCut.Holding(null!, 0));
    }

    private static int Held(ToldCampaign opinion, params CampaignScreen[] others) => OpinionCut.Of(opinion, others, new SmallGroups(everyoneTwice: true, 5));
}
