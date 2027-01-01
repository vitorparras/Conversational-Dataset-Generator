using Core.Ingestion.Contracts.Measuring;

namespace Core.Ingestion.Tests.Measuring;

/// <summary>How a campaign is kept and read back, as the parts of the progress and as the whole numbers of an opinion.</summary>
public sealed class ToldCampaignTests
{
    private static readonly ToldCampaign First = new(66, 18, 73, 230, CampaignNumbers.Items | CampaignNumbers.Open) { Open = 7, Resolved = 6, LeftOut = 5 };

    [Fact]
    public void PartsAreEachCountWithWhatTheTotalLeavesOfIt()
    {
        var parts = CampaignParts.Of(decided: 512, waiting: 20, twice: 214, items: 1240);

        Assert.Equal([512, 20, 708, 214, 1026, 1240], parts);
        Assert.Equal(new ToldCampaign(512, 20, 214, 1240), CampaignParts.Read(parts));
    }

    [Fact]
    public void CampaignsKeptAreReadBackInOrder()
    {
        var second = new ToldCampaign(80, 10, 94, 110) { Open = 14, Resolved = 20, LeftOut = 12 };

        Assert.Equal([First, second], ToldCampaign.Read(ToldCampaign.Kept(First, second)));
    }

    // The places of the divergences, which the progress leaves at zero, hold the largest total and whether it had fallen: an opinion of the same numbers is not taken for it.
    [Fact]
    public void LargestTotalAndTheFallSaidAreReadBackAndNotAsDivergences()
    {
        var progress = new ToldCampaign(80, 10, 94, 110, CampaignNumbers.Items) { Highest = 7, Fallen = true };
        var opinion = progress with { Highest = 0, Fallen = false, Open = 7, Resolved = 1 };

        Assert.Equal([80, 10, 94, 110, 1032, 7, 1, 0, 80, 10, 94, 110, 8, 7, 1, 0], ToldCampaign.Kept(progress, opinion));
        Assert.Equal([progress, opinion], ToldCampaign.Read(ToldCampaign.Kept(progress, opinion)));
    }

    // An opinion kept before the mark was has the numbers of one that counts them as resolved.
    [Fact]
    public void OpinionIsReadBackWithWhereItCountsTheChosenThatDidNotDecide()
    {
        var marked = First with { LeavesChosenOut = true };

        Assert.Equal([66, 18, 73, 230, 2120, 7, 6, 5, 66, 18, 73, 230, 72, 7, 6, 5], ToldCampaign.Kept(marked, First));
        Assert.Equal([marked, First], ToldCampaign.Read(ToldCampaign.Kept(marked, First)));
    }

    // The totals of the readings one after the other, none where the reading hid it: only a total told below another told before it says that it fell, and every reading after goes on saying so.
    [Theory]
    [InlineData(new[] { 100 }, false)]
    [InlineData(new[] { 100, 100 }, false)]
    [InlineData(new[] { 100, 0, 0, 100 }, false)]
    [InlineData(new[] { 0, 90 }, false)]
    [InlineData(new[] { 100, 0 }, false)]
    [InlineData(new[] { 100, 90 }, true)]
    [InlineData(new[] { 100, 90, 0, 0 }, true)]
    [InlineData(new[] { 100, 0, 0, 90 }, true)]
    [InlineData(new[] { 100, 90, 90, 90 }, true)]
    public void FallOfTheTotalIsSaidOnceItIsToldAndByEveryReadingAfter(int[] totals, bool says)
    {
        // As it is kept: the last reading and the one before, and no more.
        ToldCampaign[] kept = [];
        foreach (var total in totals)
        {
            var now = new ToldCampaign(0, 0, 0, total == 0 ? 90 : total, total == 0 ? CampaignNumbers.Decided : CampaignNumbers.Items).After(kept);
            kept = [.. ToldCampaign.Read(ToldCampaign.Kept([now, .. kept.Take(1)]))];
        }

        Assert.Equal(says, kept[0].SaysFell);
    }

    // Kept before the largest total was: the larger of the two is what there is.
    [Fact]
    public void ReadingsKeptWithNoLargestTotalSayTheFallBetweenThem()
    {
        var before = new ToldCampaign(0, 0, 0, 90, CampaignNumbers.Items);

        var now = new ToldCampaign(0, 0, 0, 90, CampaignNumbers.Decided).After([before, before with { Items = 100 }]);

        Assert.Equal((100, true), (now.Highest, now.SaysFell));
    }

    [Fact]
    public void CountThatDoesNotFitIsRefusedInsteadOfKeptAsAnother() =>
        Assert.Throws<OverflowException>(() => ToldCampaign.Kept(First with { Items = int.MaxValue + 1L }));

    [Fact]
    public void CountIsShownOnlyWhenItWasTold() =>
        Assert.Equal((230L, null), (First.Shown(CampaignNumbers.Items, First.Items), First.Shown(CampaignNumbers.Decided, First.Decided)));

    [Fact]
    public void NumbersNotGivenAreRefused()
    {
        Assert.Throws<ArgumentNullException>("parts", () => CampaignParts.Read(null!));
        Assert.Throws<ArgumentNullException>("kept", () => ToldCampaign.Read(null!));
        Assert.Throws<ArgumentNullException>("campaigns", () => ToldCampaign.Kept(null!));
        Assert.Throws<ArgumentNullException>("before", () => First.After(null!));
    }
}
