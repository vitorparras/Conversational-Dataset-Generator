using Core.Persistence.Content;
using Core.Persistence.Content.Reporting;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Reporting;

/// <summary>Who reaches an item to report it once its campaign is over: whoever had it while no other campaign follows, and nobody by a campaign that another followed.</summary>
[Trait("Category", "Database")]
public sealed class ReportAcrossCampaignsTests
{
    private const string Written =
        "SELECT concat_ws('|', (SELECT count(*) FROM content.personal_data_report), (SELECT count(*) FROM public.custody_event WHERE item_kind = 'report'))";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task ItemOfTheLastCampaignIsStillReportedAfterItCloses()
    {
        await using var world = await ReportedWorld.CreateAsync();
        await SeededCampaigns.CloseAsync(world.People.Content.Database.AppConnectionString, 1);

        var outcome = await world.ReportAsync(ReportedWorld.Two);

        Assert.Equal((ReportOutcome.Recorded, "open"), (outcome, await world.StatesAsync()));
    }

    [DatabaseFact]
    public async Task ConversationOfOnlyTheCampaignBeforeIsNoLongerReported()
    {
        await using var world = await ConversationAsync();
        var (inside, after) = (await RequestAsync(world, 0, 6), await RequestAsync(world, 7, 10));
        var before = await world.Reports.RecordAsync(inside, Token);
        await FollowWithoutItAsync(world.People);

        var outcome = await world.Reports.RecordAsync(after, Token);

        Assert.Equal((ReportOutcome.Recorded, ReportOutcome.ItemNotFound), (before, outcome));
        Assert.Equal("1|1", await world.People.Content.AsSuperuserInDomainAsync(1, Written));
    }

    [DatabaseFact]
    public async Task ItemOfAnotherInTheConversationSentTwiceAtOnceIsOneReportWithOneEvent()
    {
        await using var world = await ConversationAsync();
        var request = await RequestAsync(world, 0, 6);
        var outcomes = new ReportOutcome[2];

        await world.TogetherAsync(
            "SELECT 1", async () => outcomes[0] = await world.Reports.RecordAsync(request, Token), async () => outcomes[1] = await world.Reports.RecordAsync(request, Token));

        Assert.Equal([ReportOutcome.Recorded, ReportOutcome.Recorded], outcomes);
        Assert.Equal("1|1", await world.People.Content.AsSuperuserInDomainAsync(1, Written));
    }

    /// <summary>A conversation of two items, the first of the first person and the one reported of the second.</summary>
    private static async Task<ReportedWorld> ConversationAsync()
    {
        var world = new ReportedWorld { People = await AssignmentWorld.CreateAsync() };
        try
        {
            var (_, items) = await world.People.MaterialAsync("conversation", 2);
            _ = (await world.People.AssignAsync(items[0], world.People.First), await world.People.AssignAsync(items[1], world.People.Second));
            world.Item = items[1];
            return world;
        }
        catch
        {
            await world.DisposeAsync();
            throw;
        }
    }

    private static async Task<ReportRequest> RequestAsync(ReportedWorld world, int start, int end) =>
        new(world.People.First, 1, [new(world.Item, 1, start, end, await world.ClearanceAsync(world.People.First))], ReportMotive.Name);

    /// <summary>Closes the campaign and opens another, which draws none of the items there are.</summary>
    private static async Task FollowWithoutItAsync(AssignmentWorld people)
    {
        await SeededCampaigns.CloseAsync(people.Content.Database.AppConnectionString, 1);
        await SeededCampaigns.CoverAsync(people.Content.Database.AppConnectionString, 1);
        foreach (var table in new[] { "assignment", "campaign_item" })
        {
            _ = await people.Content.AsSuperuserAsync(
                $"ALTER TABLE content.{table} DISABLE TRIGGER USER; "
                + $"DELETE FROM content.{table} WHERE campaign_id = (SELECT id FROM content.campaign WHERE closed_at IS NULL); "
                + $"ALTER TABLE content.{table} ENABLE TRIGGER USER");
        }

        Assert.Equal("2|0", await people.Content.AsSuperuserInDomainAsync(
            1, "SELECT concat_ws('|', count(DISTINCT c.id), count(i.item_id) FILTER (WHERE c.closed_at IS NULL)) FROM content.campaign c LEFT JOIN content.campaign_item i ON i.campaign_id = c.id"));
    }
}
