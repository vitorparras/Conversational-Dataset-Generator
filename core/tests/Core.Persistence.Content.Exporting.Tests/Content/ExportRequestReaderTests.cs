using Core.Persistence.Content;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Content.Reading;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Reversal;
using static Core.Persistence.Tests.Content.SeededExportRequests;

namespace Core.Persistence.Tests.Content;

/// <summary>Who curates reads the request as it was asked for; who receives it and the contract open only after the chain recorded the reading, which never says what they are.</summary>
[Trait("Category", "Database")]
public sealed class ExportRequestReaderTests
{
    private const string Events = "SELECT count(*) FROM public.custody_event WHERE step = 'export_request_read'";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task RequestIsReadAsItWasAskedFor()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await AskAsync(world);

        var read = Assert.IsType<AskedExport>(await ExportListing.RequestAsync(world.DataSource, ContentActor.Person(Curator), 1, request, Token));

        Assert.Equal((request, "zqx_restrito", true, Digest, Curator), (read.Id, read.Condition, read.LeavesOut, read.Digest, read.RequestedBy));
        Assert.Equal((ExportRequestStanding.Waiting, null, null, null, false), (read.Standing, read.Check, read.Reason, read.ValidUntil, read.HoldsFor(Digest)));
        Assert.Equal(new ExportTotals(12, 5, 0), read.Totals);
        Assert.Equal(await world.AsSuperuserInDomainAsync(1, "SELECT requested_at FROM content.export_request"), read.RequestedAt.UtcDateTime);
        Assert.Equal(0L, await world.ScalarAsync(Events));
    }

    [DatabaseFact]
    public async Task ReadingWhoReceivesIsOneEventThatSaysNeitherValue()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await AskAsync(world, "zqx-quem-recebe", "zqx-referencia");
        var campaign = (long)(await world.AsSuperuserInDomainAsync(1, "SELECT max(id) FROM content.campaign"))!;
        _ = await AskOfAsync(world, campaign, "zqx-outro-destino", "zqx-outro-contrato");

        var parties = await world.ExportRequestReader.PartiesAsync(new CampaignAct(1, Curator), request, Token);

        Assert.Equal((ContentReadOutcome.Read, "zqx-quem-recebe", "zqx-referencia"), (parties.Outcome, parties.Recipient, parties.Contract));
        Assert.Equal("ExportParties { Outcome = Read }", parties.ToString());
        Assert.Equal(
            $"3|export_request|{request}|administrative_act|",
            await world.ScalarAsync("SELECT concat(actor_person_id, '|', item_kind, '|', item_id, '|', reason, '|', reference) FROM public.custody_event WHERE step = 'export_request_read'"));
        Assert.Equal(1L, await world.ScalarAsync(Events));
    }

    [DatabaseFact]
    public async Task WithTheChainBrokenNothingIsOpenedNorDecided()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await AskAsync(world);
        var act = new CampaignAct(1, await ReversalAsks.SecondCuratorAsync(world));
        await CheckAsync(world, request);
        await world.BreakTheChainAsync();

        var parties = await world.ExportRequestReader.PartiesAsync(act, request, Token);
        var approved = await world.ExportDecisions.ApproveAsync(act, request, Digest, Token);
        var refused = await world.ExportDecisions.RefuseAsync(act, request, ExportRefusalReason.Other, Token);

        Assert.Equal((ContentReadOutcome.NotRecorded, null, null), (parties.Outcome, parties.Recipient, parties.Contract));
        Assert.Equal((CampaignOutcome.NotRecorded, CampaignOutcome.NotRecorded), (approved.Outcome, refused.Outcome));
        Assert.Equal((0L, 0L), (await world.ScalarAsync(Events), await world.AsSuperuserInDomainAsync(1, "SELECT count(*) FROM content.export_decision")));
    }

    [DatabaseFact]
    public async Task WhoDoesNotCurateAndAnotherDomainReadNothingAndLeaveNoEvent()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await AskAsync(world);

        foreach (var (domain, person) in new[] { (1, 1L), (2, Curator) })
        {
            var read = await ExportListing.RequestAsync(world.DataSource, ContentActor.Person(person), domain, request, Token);
            var parties = await world.ExportRequestReader.PartiesAsync(new CampaignAct(domain, person), request, Token);
            Assert.Equal((null, new ExportParties(ContentReadOutcome.NotFound)), (read, parties));
        }

        Assert.Equal(0L, await world.ScalarAsync(Events));
    }

    [DatabaseFact]
    public async Task ReasonOfARefusalOutOfTheListIsNotReadAsAnother()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await AskAsync(world);
        var act = new CampaignAct(1, await ReversalAsks.SecondCuratorAsync(world));
        await CheckAsync(world, request);
        Assert.Equal(CampaignOutcome.Done, (await world.ExportDecisions.RefuseAsync(act, request, ExportRefusalReason.Other, Token)).Outcome);
        Assert.Equal(1, await world.AsSuperuserAsync(
            "ALTER TABLE content.export_decision DROP CONSTRAINT export_decision_reason_listed; ALTER TABLE content.export_decision DISABLE TRIGGER USER; "
            + "UPDATE content.export_decision SET reason = 'zqx'; ALTER TABLE content.export_decision ENABLE TRIGGER USER"));

        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => ExportListing.RequestAsync(world.DataSource, ContentActor.Person(Curator), 1, request, Token));
    }

    [DatabaseFact]
    public async Task ValueUnderALabelNotLoadedIsNotOpenedNorRecorded()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await AskAsync(world);
        using var without = SyntheticCustody.Holding("texto-bruto/2/v1");
        var reader = new ExportRequestReader(world.DataSource, without.Content, new CustodyChain(world.DataSource));

        var parties = await reader.PartiesAsync(new CampaignAct(1, Curator), request, Token);

        Assert.Equal((new ExportParties(ContentReadOutcome.LabelMissing), 0L), (parties, await world.ScalarAsync(Events)));
    }
}
