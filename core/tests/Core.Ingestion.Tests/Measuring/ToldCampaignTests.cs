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
    }
}
