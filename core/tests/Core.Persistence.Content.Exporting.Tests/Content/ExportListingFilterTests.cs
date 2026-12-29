using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Custody;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Reversal;
using static Core.Persistence.Tests.Content.SeededExportRequests;
using static Core.Persistence.Tests.Content.SeededExportRuns;

namespace Core.Persistence.Tests.Content;

/// <summary>The list of the requests keeps what the filter asks for, counts only what it keeps, and says of each request its last production and its delivery.</summary>
[Trait("Category", "Database")]
public sealed class ExportListingFilterTests
{
    private static readonly CampaignAct Act = new(1, Curator);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task PeriodKeepsFromItsStartToBeforeItsEnd()
    {
        await using var world = await ContentWorld.CreateAsync();
        var first = await AskAsync(world);
        var campaign = await CampaignAsync(world);
        long[] requests = [first, await AskOfAsync(world, campaign), await AskOfAsync(world, campaign)];
        for (var place = 0; place < requests.Length; place++)
        {
            _ = await world.AsSuperuserInDomainAsync(
                1,
                "ALTER TABLE content.export_request DISABLE TRIGGER USER; "
                + $"UPDATE content.export_request SET requested_at = timestamptz '2026-12-01 00:00:00+00' + interval '{place} days' WHERE id = {requests[place]}");
        }

        var second = new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);

        Assert.Equal([requests[2], requests[1]], await KeptAsync(world, new ExportFilter { Start = second }));
        Assert.Equal([requests[0]], await KeptAsync(world, new ExportFilter { End = second }));
        Assert.Equal([requests[1]], await KeptAsync(world, new ExportFilter { Start = second, End = second.AddDays(1) }));
        Assert.Equal([requests[2], requests[1], requests[0]], await KeptAsync(world, new ExportFilter()));
    }

    // The approval of the one delivered has run out too, and it is still only among those delivered.
    [DatabaseFact]
    public async Task EachStandingKeepsOnlyItsOwnAndTheDeliveredStandsInNoOther()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (delivered, _) = await ProducedAsync(world);
        Assert.Equal(CampaignOutcome.Done, (await world.ExportDeliveries.DeliverAsync(Act, delivered, Delivery, Token)).Outcome);
        var campaign = await CampaignAsync(world);
        var other = new CampaignAct(1, await world.PersonAsync("zqx-curator-2"));
        var waiting = await AskOfAsync(world, campaign);
        var refused = await AskOfAsync(world, campaign);
        Assert.Equal(CampaignOutcome.Done, (await world.ExportDecisions.RefuseAsync(other, refused, ExportRefusalReason.Other, Token)).Outcome);
        long[] approved = [await AskOfAsync(world, campaign), await AskOfAsync(world, campaign)];
        foreach (var request in approved)
        {
            await CheckAsync(world, request);
            Assert.Equal(CampaignOutcome.Done, (await world.ExportDecisions.ApproveAsync(other, request, Digest, Token)).Outcome);
        }

        _ = await world.AsSuperuserInDomainAsync(
            1,
            $"ALTER TABLE content.export_decision DISABLE TRIGGER USER; UPDATE content.export_decision SET valid_until = clock_timestamp() WHERE request_id IN ({delivered}, {approved[1]})");

        Assert.Equal([waiting], await KeptAsync(world, new ExportFilter { Standing = ExportRequestStanding.Waiting }));
        Assert.Equal([refused], await KeptAsync(world, new ExportFilter { Standing = ExportRequestStanding.Refused }));
        Assert.Equal([approved[0]], await KeptAsync(world, new ExportFilter { Standing = ExportRequestStanding.Approved }));
        Assert.Equal([approved[1]], await KeptAsync(world, new ExportFilter { Standing = ExportRequestStanding.Expired }));
        Assert.Equal([delivered], await KeptAsync(world, new ExportFilter { IsDelivered = true }));
    }

    [DatabaseFact]
    public async Task MarkKeepsTheRequestItWasDeliveredForAndOnlyInItsDomain()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (request, run) = await ProducedAsync(world);
        var other = await AskOfAsync(world, await CampaignAsync(world));
        var before = await ListAsync(world, Act, new ExportFilter());
        Assert.Equal(CampaignOutcome.Done, (await world.ExportDeliveries.DeliverAsync(Act, request, Delivery, Token)).Outcome);
        var marked = new ExportFilter { Mark = Delivery.Mark };

        var found = Assert.Single((await ListAsync(world, Act, marked)).Requests);

        Assert.Equal((request, run, Digests.Content), (found.Id, found.Run!.Id, found.Run.Content));
        Assert.Equal((Delivery.Mark, Delivery.Archive), (found.Handover!.Mark, found.Handover.Archive));
        Assert.InRange(found.Handover.At, DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddMinutes(5));
        Assert.Equal([(other, null, null), (request, run, null)], before.Requests.Select(asked => (asked.Id, asked.Run?.Id, asked.Handover)));
        Assert.Empty(await KeptAsync(world, new ExportFilter { Mark = "ZXWVTSRQPNML" }));
        var elsewhere = await ListAsync(world, new CampaignAct(2, Curator), marked);
        Assert.Equal((0, 0), (elsewhere.Requests.Count, elsewhere.Total));
    }

    [DatabaseFact]
    public async Task ProductionToldIsTheLastOne()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ApprovedAsync(world);
        _ = await SealAsync(world, CustodyAuthor.System);
        _ = await BlockedAsync(world, request, Digests.Content, Outside);

        var stopped = Assert.Single((await ListAsync(world, Act, new ExportFilter())).Requests).Run;
        var again = await SendAsync(world, request);
        var open = Assert.Single((await ListAsync(world, Act, new ExportFilter())).Requests).Run;

        Assert.Equal((ExportRunCheck.Residue, null), (stopped!.StoppedAt, stopped.Content));
        Assert.Equal((again, null, null), (open!.Id, open.StoppedAt, open.Content));
    }

    [DatabaseFact]
    public async Task ProductionToldOfTheOneDeliveredIsTheOneDeliveredEvenAfterAnother()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (request, run) = await ProducedAsync(world);
        Assert.Equal(CampaignOutcome.Done, (await world.ExportDeliveries.DeliverAsync(Act, request, Delivery, Token)).Outcome);
        var again = await SendAsync(world, request);

        var told = Assert.Single((await ListAsync(world, Act, new ExportFilter())).Requests);

        Assert.True(again > run);
        Assert.Equal((run, Digests.Content, Delivery.Mark), (told.Run!.Id, told.Run.Content, told.Handover!.Mark));
    }

    [DatabaseFact]
    public async Task HistoryHasTheActsOfItsRequestAloneAndOnlyInItsDomain()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (request, run) = await ProducedAsync(world);
        var other = await AskOfAsync(world, await CampaignAsync(world));

        var told = await ExportListing.HistoryAsync(world.DataSource, Act, request, Token);

        Assert.Equal((request, run), (told!.Id, told.Run!.Id));
        Assert.Equal([CustodyStep.ExportRequested, CustodyStep.ExportApproved, CustodyStep.ExportRequested, CustodyStep.ExportProduced], told.Acts.Select(act => act.Step));
        Assert.Equal([false, false, false, true], told.Acts.Select(act => act.Person is null));
        Assert.Single((await ExportListing.HistoryAsync(world.DataSource, Act, other, Token))!.Acts);
        Assert.Null(await ExportListing.HistoryAsync(world.DataSource, new CampaignAct(2, Curator), request, Token));
        Assert.Null(await ExportListing.HistoryAsync(world.DataSource, Act, other + 1000, Token));
    }

    [DatabaseFact]
    public async Task PagesAndTotalAreOfWhatTheFilterKeeps()
    {
        await using var world = await ContentWorld.CreateAsync();
        var refused = await AskAsync(world);
        var campaign = await CampaignAsync(world);
        for (var asked = 0; asked <= ExportPage.Size; asked++)
        {
            _ = await AskOfAsync(world, campaign);
        }

        var other = new CampaignAct(1, await ReversalAsks.SecondCuratorAsync(world));
        Assert.Equal(CampaignOutcome.Done, (await world.ExportDecisions.RefuseAsync(other, refused, ExportRefusalReason.Other, Token)).Outcome);
        var waiting = new ExportFilter { Standing = ExportRequestStanding.Waiting };

        var first = await ListAsync(world, Act, waiting);
        var second = await ListAsync(world, Act, waiting, page: 2);

        Assert.Equal((ExportPage.Size, ExportPage.Size + 1), (first.Requests.Count, first.Total));
        Assert.Equal((refused + 1, ExportPage.Size + 1), (Assert.Single(second.Requests).Id, second.Total));
    }

    private static async Task<long> CampaignAsync(ContentWorld world) => (long)(await world.AsSuperuserInDomainAsync(1, "SELECT max(id) FROM content.campaign"))!;

    private static async Task<IEnumerable<long>> KeptAsync(ContentWorld world, ExportFilter filter)
    {
        var found = await ListAsync(world, Act, filter);
        Assert.Equal(found.Requests.Count, found.Total);
        return found.Requests.Select(request => request.Id);
    }

    private static Task<ExportPage> ListAsync(ContentWorld world, CampaignAct act, ExportFilter filter, int page = 1) =>
        ExportListing.RequestsAsync(world.DataSource, act, filter, page, Token);
}
