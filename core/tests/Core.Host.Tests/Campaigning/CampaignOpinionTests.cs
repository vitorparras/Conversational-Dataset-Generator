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
        Assert.Equal(3, Readiness.Parse(CampaignOpinion.Judge(Of(20) with { Others = null })).Counts.Held);
        Assert.Equal(0, Readiness.Parse(CampaignOpinion.Judge(Of(20))).Counts.Held);
    }

    // Of the 7 nobody decided, 6 are out for several reasons, so the 10 out for one reason less the 7 are no 3 items of it: that would be all of them out for it.
    [Fact]
    public void OneReasonAloneMayLeaveOutOnlySomeOfTheOnesNobodyDecided()
    {
        var resolved = new StandingItem(0, 2, 2) { Diverged = true, Decided = true, Chosen = false };
        StandingItem[] items =
        [
            .. OpinionCase.Settled(1, 150), .. OpinionCase.Undecided(151, 1), .. OpinionCase.Items(152, 6, new StandingItem(0, 2, 2) { Reasons = [OpinionCase.Context, "zqx-outro"] }),
            .. OpinionCase.Items(158, 9, resolved with { Reasons = [OpinionCase.Context] }), .. OpinionCase.Items(167, 14, resolved), .. OpinionCase.Items(181, 20, resolved with { Chosen = true }),
        ];
        var now = new ToldCampaign(200, 0, 200, 200);
        var standing = new CampaignStanding(Closed: true, items, Measured: true)
        {
            Limit = OpinionCase.Limit,
            Told = now,
            ReadTwice = 200,
            EveryoneTwice = true,
            Others = [new CampaignScreen(now, new MeasuredCounts(193, 43, 0, 7, 0, EveryReplicated: false))],
        };

        var counts = Readiness.Parse(CampaignOpinion.Judge(standing)).Counts;

        Assert.Equal([10, 14, 6], counts.Excluded.OrderBy(left => left.Key == ReadinessItem.Several).ThenBy(left => left.Value).Select(left => left.Value));
        Assert.Equal(0, counts.Held);
    }

    [Fact]
    public void TheLastTwoOpinionsAreWeighed()
    {
        int[] counts = [20, 30, 40];
        KeptOpinion[] given = [.. counts.Select(count => new KeptOpinion(CampaignOpinion.Judge(Of(count)), new string('a', 64), DateTimeOffset.UnixEpoch))];

        Assert.Equal([30, 40], CampaignOpinion.Telling(given, OpinionCase.Limit).Select(screen => screen.At.Decided));
    }

    [Fact]
    public void OpinionKeptBeforeItSaidWhereTheCampaignWasIsNotWeighed()
    {
        var after = new KeptOpinion(CampaignOpinion.Judge(Of(60) with { Given = [OpinionCase.OfBefore] }), new string('b', 64), DateTimeOffset.UnixEpoch);

        Assert.Empty(CampaignOpinion.Telling([OpinionCase.OfBefore], OpinionCase.Limit));
        Assert.Equal([60], CampaignOpinion.Telling([OpinionCase.OfBefore, after], OpinionCase.Limit).Select(screen => screen.At.Decided));
    }

    [Fact]
    public void OpinionWithoutTheMarkIsWeighedAsOneThatCountsTheChosenThatDidNotDecideAsResolved()
    {
        var text = CampaignOpinion.Judge(Of(20));
        var unmarked = text.Replace("\"leaves_chosen_out\":true,", string.Empty, StringComparison.Ordinal);
        KeptOpinion[] given = [.. new[] { unmarked, text }.Select(one => new KeptOpinion(one, new string('a', 64), DateTimeOffset.UnixEpoch))];

        Assert.NotEqual(text, unmarked);
        Assert.Equal([false, true], CampaignOpinion.Telling(given, OpinionCase.Limit).Select(screen => screen.At.LeavesChosenOut));
    }

    private static CampaignStanding Of(int settled) => new(Closed: true, [.. OpinionCase.Settled(1, settled)], Measured: true)
    {
        Limit = OpinionCase.Limit,
        Told = new ToldCampaign(settled, 0, settled, settled),
        ReadTwice = settled,
        Others = [],
    };
}
