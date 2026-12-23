using Core.Agreement;
using Core.Host.Campaigning;
using Core.Ingestion.Contracts.Measuring;
using Core.Persistence.Content.Opinions;

namespace Core.Host.Tests.Campaigning;

/// <summary>How far an opinion holds its counts back by what the other screens told when it was given.</summary>
public sealed class CampaignOpinionTests
{
    // The opinion publishes the progress before it, which can only count on what the opinion never holds back.
    [Fact]
    public void WhileTheProgressIsStillToTellTheOpinionHoldsEveryCountItMay()
    {
        var standing = new CampaignStanding(Closed: true, [.. OpinionCase.Settled(1, 20)], Measured: true) { Limit = OpinionCase.Limit, Told = new ToldCampaign(20, 0, 20, 20), ReadTwice = 20 };

        Assert.Equal(3, Readiness.Parse(CampaignOpinion.Judge(standing)).Counts.Held);
        Assert.Equal(0, Readiness.Parse(CampaignOpinion.Judge(standing with { Others = [] })).Counts.Held);
    }
}
