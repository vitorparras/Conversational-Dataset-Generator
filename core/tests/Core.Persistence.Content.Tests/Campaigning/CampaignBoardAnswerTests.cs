using Core.Persistence.Content;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>What the board answers of a campaign with no text left and of one already closed.</summary>
[Trait("Category", "Database")]
public sealed class CampaignBoardAnswerTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task WithEveryItemEmptiedTheBoardCountsNone()
    {
        await using var read = await RedistributionCase.CreateAsync(morePeople: 0, moreItems: 0);
        _ = await read.OpenAsync(100);
        Assert.Equal((2, 2), await CountedAsync(read));
        foreach (var item in read.Items)
        {
            var emptied = await read.Ready.World.Content.Emptier.EmptyAsync(
                new ItemEmptying(ContentActor.Person(read.Ready.World.Curator), 1, item, EmptyingMotive.ContractRequirement, "PROT-2026/0042"), Token);
            Assert.Equal(EmptyingOutcome.Emptied, emptied.Outcome);
        }

        Assert.Equal((0, 0), await CountedAsync(read));
    }

    [DatabaseFact]
    public async Task ReadingsLeftAreOfferedToNobodyOnceTheCampaignIsClosed()
    {
        await using var left = await RedistributionCase.CreateAsync();
        var campaign = await left.OpenAsync(50);
        await SeededGrants.RevokeAsync(left.Ready.World.Content.Database, left.First, "zqx-domain-a");
        var open = await left.BoardAsync();
        Assert.Equal(CampaignOutcome.Done, await left.Ready.CloseAsync(campaign));

        var closed = await left.BoardAsync();

        Assert.NotEmpty(open.Receives);
        Assert.Equal((false, open.Left, 0), (closed.Open, closed.Left, closed.Receives.Count));
    }

    private static async Task<(int Items, int Pairs)> CountedAsync(RedistributionCase of)
    {
        var board = await of.BoardAsync();
        return (board.Items, board.Pairs);
    }
}
