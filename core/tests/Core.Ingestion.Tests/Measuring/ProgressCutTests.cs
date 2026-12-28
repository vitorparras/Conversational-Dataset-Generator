using Core.Ingestion.Contracts.Measuring;

namespace Core.Ingestion.Tests.Measuring;

/// <summary>Which counts the progress tells by itself and after its last publication, with the limit of five, in a campaign whose every item is of two people.</summary>
public sealed class ProgressCutTests
{
    private const CampaignNumbers Everything = CampaignNumbers.Decided | CampaignNumbers.Waiting | CampaignNumbers.Twice | CampaignNumbers.Items | CampaignNumbers.Rest;

    private static SmallGroups Groups => new(everyoneTwice: true, 5);

    // Three decided hide, and one of the waiting and the rest with them: the larger stays.
    [Theory]
    [InlineData(150, CampaignNumbers.Waiting)]
    [InlineData(40, CampaignNumbers.Rest)]
    public void LargerOfTheWaitingAndTheRestIsKept(int waiting, CampaignNumbers kept) =>
        Assert.Equal(kept | CampaignNumbers.Twice | CampaignNumbers.Items, Told(new ToldCampaign(3, waiting, 50, 200)));

    // The rest of 60 would give back the 4 decided by the total, so the waiting is told, which are none.
    [Fact]
    public void SmallerIsKeptWithTheReadTwiceWhenTheLargerGivesAGroupBack() =>
        Assert.Equal(CampaignNumbers.Waiting | CampaignNumbers.Twice | CampaignNumbers.Items, Told(new ToldCampaign(4, 0, 50, 64)));

    // The 60 read twice would give back the 4 nobody read, too.
    [Fact]
    public void SmallerIsKeptAloneWhenTheReadTwiceGiveAGroupBackToo() =>
        Assert.Equal(CampaignNumbers.Waiting | CampaignNumbers.Items, Told(new ToldCampaign(4, 0, 60, 64)));

    // The total and the decided are both 4 away from the decided told before; the read twice and the rest are not.
    [Fact]
    public void TotalIsHiddenWhenEveryChoiceWithItGivesAGroupBackBesideTheLastPublication()
    {
        var now = new ToldCampaign(200, 0, 60, 200);

        Assert.Equal((Everything, CampaignNumbers.Twice | CampaignNumbers.Rest), (Told(now), Told(now, now with { Decided = 196, Told = CampaignNumbers.Decided })));
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(4, false)]
    [InlineData(5, true)]
    public void CountIsSizableWhenItIsZeroOrReachesTheLimit(int count, bool sizable) =>
        Assert.Equal(sizable, ProgressCut.Sizable(new ToldCampaign(count, 60, 50, 200), 5).HasFlag(CampaignNumbers.Decided));

    [Fact]
    public void CountsNotGivenAreRefused()
    {
        var now = new ToldCampaign(0, 0, 0, 0);

        Assert.Throws<ArgumentNullException>("now", () => ProgressCut.Of(null!, null, [], Groups));
        Assert.Throws<ArgumentNullException>("others", () => ProgressCut.Of(now, null, null!, Groups));
        Assert.Throws<ArgumentNullException>("groups", () => ProgressCut.Of(now, null, [], null!));
        Assert.Throws<ArgumentNullException>("counts", () => ProgressCut.Sizable(null!, 5));
    }

    private static CampaignNumbers Told(ToldCampaign now, ToldCampaign? before = null) => ProgressCut.Of(now, before, [], Groups);
}
