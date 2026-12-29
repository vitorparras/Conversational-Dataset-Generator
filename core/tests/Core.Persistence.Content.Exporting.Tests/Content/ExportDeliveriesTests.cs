using Core.Persistence.Content;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Custody;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Reversal;
using static Core.Persistence.Tests.Content.SeededExportRequests;
using static Core.Persistence.Tests.Content.SeededExportRuns;

namespace Core.Persistence.Tests.Content;

/// <summary>An export is handed over once, to who asked for it, as it was approved and produced, and the chain says which delivery it was and never to whom it goes.</summary>
[Trait("Category", "Database")]
public sealed class ExportDeliveriesTests
{
    private const string Kept =
        "SELECT (SELECT count(*) FROM content.export_delivery) || '|' || (SELECT count(*) FROM public.custody_event WHERE step = 'export_delivered')";

    private static readonly CampaignAct Act = new(1, Curator);

    private static ExportDelivery Another => Delivery with { Mark = "ZXWVTSRQPNML" };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task ChainCarriesTheMarkAndNoRecipient()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (request, run) = await ProducedAsync(world);

        var delivered = await world.ExportDeliveries.DeliverAsync(Act, request, Delivery, Token);

        var id = await world.AsSuperuserInDomainAsync(1, "SELECT id FROM content.export_delivery");
        Assert.Equal(CampaignOutcome.Done, delivered.Outcome);
        Assert.Equal(
            $"export_request|{request}|export_delivered|administrative_act|entrega={id};producao={run};marca={Delivery.Mark};conteudo={Digests.Content};arquivo={Delivery.Archive};condicao=zqx_restrito|{Curator}",
            await ReversalAsks.LastEventAsync(world));
        Assert.Equal(0L, await world.ScalarAsync("SELECT count(*) FROM public.custody_event e WHERE e::text LIKE '%zqx-destino%' OR e::text LIKE '%zqx-contrato%'"));
    }

    [DatabaseFact]
    public async Task MarkLeadsToTheDelivery()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (request, run) = await ProducedAsync(world);
        Assert.Equal(CampaignOutcome.Done, (await world.ExportDeliveries.DeliverAsync(Act, request, Delivery, Token)).Outcome);

        var found = await world.AsSuperuserInDomainAsync(
            1,
            "SELECT request_id || '/' || run_id || '/' || delivered_by || '/' || condition || '/' || (delivered_at BETWEEN now() - interval '5 minutes' AND now()) FROM content.export_delivery WHERE mark = @mark",
            ("mark", Delivery.Mark));

        Assert.Equal($"{request}/{run}/{Curator}/zqx_restrito/true", found);
    }

    [DatabaseFact]
    public async Task RequestTellsItsDeliveryToWhoCuratesItsDomainAlone()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (request, _) = await ProducedAsync(world);
        var before = await ReadAsync(Act);
        Assert.Equal(CampaignOutcome.Done, (await world.ExportDeliveries.DeliverAsync(Act, request, Delivery, Token)).Outcome);

        var read = await ReadAsync(Act);

        Assert.Equal((null, Digests.Content), (before!.Handover, before.Run!.Content));
        Assert.Equal((Delivery.Mark, Delivery.Content, Delivery.Archive), (read!.Handover!.Mark, read.Run!.Content, read.Handover.Archive));
        Assert.Null(await ReadAsync(Act with { DomainId = 2 }));
        Assert.Null(await ReadAsync(Act with { PersonId = 999 }));

        Task<AskedExport?> ReadAsync(CampaignAct act) => ExportListing.RequestAsync(world.DataSource, ContentActor.Person(act.PersonId), act.DomainId, request, Token);
    }

    [DatabaseFact]
    public async Task MarkOfAnotherDeliveryIsRefusedAndNothingIsKept()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (first, _) = await ProducedAsync(world);
        Assert.Equal(CampaignOutcome.Done, (await world.ExportDeliveries.DeliverAsync(Act, first, Delivery, Token)).Outcome);
        var second = await ProducedAgainAsync(world);

        var taken = await world.ExportDeliveries.DeliverAsync(Act, second, Delivery, Token);
        var kept = await KeptAsync(world);
        var another = await world.ExportDeliveries.DeliverAsync(Act, second, Another, Token);

        Assert.Equal((CampaignOutcome.MarkTaken, "1|1", CampaignOutcome.Done), (taken.Outcome, kept, another.Outcome));
    }

    [DatabaseFact]
    public async Task DeliveryCarriesTheConditionOfTheSet()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (request, _) = await ProducedAsync(world);

        var delivered = await world.ExportDeliveries.DeliverAsync(Act, request, Delivery with { Selection = _ => new ExportDeliverySet(Digest, "zqx_livre") }, Token);

        Assert.Equal((CampaignOutcome.Done, "zqx_livre"), (delivered.Outcome, await world.AsSuperuserInDomainAsync(1, "SELECT condition FROM content.export_delivery")));
    }

    [DatabaseFact]
    public async Task SecondRetrievalIsRefused()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (request, _) = await ProducedAsync(world);

        var first = await world.ExportDeliveries.DeliverAsync(Act, request, Delivery, Token);
        var second = await world.ExportDeliveries.DeliverAsync(Act, request, Another, Token);

        Assert.Equal((CampaignOutcome.Done, CampaignOutcome.AlreadyDelivered, "1|1"), (first.Outcome, second.Outcome, await KeptAsync(world)));
    }

    [DatabaseFact]
    public async Task TwoClicksDeliverOnce()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (request, _) = await ProducedAsync(world);

        var both = await Task.WhenAll(world.ExportDeliveries.DeliverAsync(Act, request, Delivery, Token), world.ExportDeliveries.DeliverAsync(Act, request, Another, Token));

        Assert.Equal([CampaignOutcome.Done, CampaignOutcome.AlreadyDelivered], both.Select(one => one.Outcome).OrderBy(outcome => outcome != CampaignOutcome.Done));
        Assert.Equal("1|1", await KeptAsync(world));
    }

    [DatabaseFact]
    public async Task AnotherPersonCannotRetrieve()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (request, _) = await ProducedAsync(world);

        var approver = await world.ExportDeliveries.DeliverAsync(Act with { PersonId = await world.PersonAsync("zqx-curator-2") }, request, Delivery, Token);
        var notCurating = await world.ExportDeliveries.DeliverAsync(Act with { PersonId = 1 }, request, Delivery, Token);

        Assert.Equal((CampaignOutcome.NotRequester, CampaignOutcome.NotCuration, "0|0"), (approver.Outcome, notCurating.Outcome, await KeptAsync(world)));
    }

    [DatabaseFact]
    public async Task RequestOfAnotherDomainAnswersAsOneThatDoesNotExist()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (request, _) = await ProducedAsync(world);

        var ofAnother = await world.ExportDeliveries.DeliverAsync(Act with { DomainId = 2 }, request, Delivery, Token);
        var ofNone = await world.ExportDeliveries.DeliverAsync(Act, request + 1000, Delivery, Token);

        Assert.Equal((CampaignOutcome.RequestUnknown, CampaignOutcome.RequestUnknown, "0|0"), (ofAnother.Outcome, ofNone.Outcome, await KeptAsync(world)));
    }

    [DatabaseFact]
    public async Task ChangedSetIsNotDelivered()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (request, _) = await ProducedAsync(world);

        var changed = await world.ExportDeliveries.DeliverAsync(Act, request, Delivery with { Selection = _ => new ExportDeliverySet(Digests.Content, "zqx_restrito") }, Token);
        var stopped = await world.ExportDeliveries.DeliverAsync(Act, request, Delivery with { Selection = _ => null }, Token);

        Assert.Equal((CampaignOutcome.Changed, CampaignOutcome.Changed, "0|0"), (changed.Outcome, stopped.Outcome, await KeptAsync(world)));
    }

    [DatabaseFact]
    public async Task ApprovalThatRanOutDeliversNothing()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (request, _) = await ProducedAsync(world);
        await ExpireAsync(world);

        var refused = await world.ExportDeliveries.DeliverAsync(Act, request, Delivery, Token);

        Assert.Equal((CampaignOutcome.NotApproved, "0|0"), (refused.Outcome, await KeptAsync(world)));
    }

    [DatabaseFact]
    public async Task ContentOtherThanTheOneProducedIsNotDelivered()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (request, _) = await ProducedAsync(world);

        var otherContent = await world.ExportDeliveries.DeliverAsync(Act, request, Delivery with { Content = Digest }, Token);
        _ = await SendAsync(world, request);
        var beingProduced = await world.ExportDeliveries.DeliverAsync(Act, request, Delivery, Token);

        Assert.Equal((CampaignOutcome.Outdated, CampaignOutcome.Outdated, "0|0"), (otherContent.Outcome, beingProduced.Outcome, await KeptAsync(world)));
    }

    [DatabaseFact]
    public async Task TamperingNotDecidedAndChainBrokenDeliverNothing()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (request, _) = await ProducedAsync(world);

        await TamperedAsync(world);
        var tampered = await world.ExportDeliveries.DeliverAsync(Act, request, Delivery, Token);
        await world.BreakTheChainAsync();
        var broken = await world.ExportDeliveries.DeliverAsync(Act, request, Delivery, Token);

        Assert.All([tampered, broken], one => Assert.Equal((CampaignOutcome.NotRecorded, CustodyOutcome.ChainBroken), (one.Outcome, one.Refusal?.Outcome)));
        Assert.Equal("0|0", await KeptAsync(world));
    }

    [DatabaseFact]
    public async Task ChainAlteredAndNotYetFoundOutDeliversNothing()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (request, _) = await ProducedAsync(world);
        _ = await world.AsSuperuserInDomainAsync(
            1,
            "ALTER TABLE public.custody_event DISABLE TRIGGER custody_event_never_changed; "
            + "UPDATE public.custody_event SET item_id = item_id + 1 WHERE step = 'export_requested'; "
            + "ALTER TABLE public.custody_event ENABLE ALWAYS TRIGGER custody_event_never_changed");

        var refused = await world.ExportDeliveries.DeliverAsync(Act, request, Delivery, Token);

        Assert.Equal((CampaignOutcome.NotRecorded, CustodyOutcome.ChainBroken, "0|0"), (refused.Outcome, refused.Refusal?.Outcome, await KeptAsync(world)));
    }

    [DatabaseFact]
    public async Task TamperingRecordedDuringTheDeliveryStopsIt()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (request, _) = await ProducedAsync(world);

        var refused = await world.ExportDeliveries.DeliverAsync(Act, request, Meanwhile(() => TamperedAsync(world)), Token);

        Assert.Equal((CampaignOutcome.NotRecorded, CustodyOutcome.ChainBroken, "0|0"), (refused.Outcome, refused.Refusal?.Outcome, await KeptAsync(world)));
    }

    [DatabaseFact]
    public async Task ProductionAskedDuringTheDeliveryComesAfterItAndGivesNoSecondOne()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (request, run) = await ProducedAsync(world);
        var asked = 0L;

        var delivered = await world.ExportDeliveries.DeliverAsync(Act, request, Meanwhile(async () => asked = await SendAsync(world, request)), Token);
        var runs = await world.AsSuperuserInDomainAsync(1, "SELECT string_agg(id || ':' || state, ',' ORDER BY id) FROM content.export_run");
        var whileQueued = await world.ExportDeliveries.DeliverAsync(Act, request, Another, Token);
        var produced = await world.ExportRuns.ProduceAsync(1, asked, Digests, Versions, Token);
        var onceReady = await world.ExportDeliveries.DeliverAsync(Act, request, Another, Token);

        Assert.Equal($"{run}:ready,{asked}:queued", runs);
        Assert.Equal(ExportRunOutcome.Ready, produced.Outcome);
        Assert.Equal((CampaignOutcome.Done, CampaignOutcome.Outdated, CampaignOutcome.AlreadyDelivered), (delivered.Outcome, whileQueued.Outcome, onceReady.Outcome));
        Assert.Equal("1|1", await KeptAsync(world));
        Assert.Equal(run, await world.AsSuperuserInDomainAsync(1, "SELECT run_id FROM content.export_delivery"));
    }

    [DatabaseFact]
    public async Task ProductionClosedWithOtherContentDuringTheDeliveryStopsIt()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (request, _) = await ProducedAsync(world);

        var refused = await world.ExportDeliveries.DeliverAsync(Act, request, Meanwhile(ProduceAgainAsync), Token);

        Assert.Equal((CampaignOutcome.Outdated, "0|0"), (refused.Outcome, await KeptAsync(world)));

        async Task ProduceAgainAsync()
        {
            var again = await SendAsync(world, request);
            Assert.Equal(ExportRunOutcome.Ready, (await world.ExportRuns.ProduceAsync(1, again, Digests with { Content = Digest }, Versions, Token)).Outcome);
        }
    }

    // The set of the first request, asked for again and approved by another person.
    private static async Task<long> ProducedAgainAsync(ContentWorld world)
    {
        var request = await AskOfAsync(world, (long)(await world.AsSuperuserInDomainAsync(1, "SELECT max(id) FROM content.campaign"))!);
        await CheckAsync(world, request);
        var approves = new CampaignAct(1, await ReversalAsks.SecondCuratorAsync(world, "zqx-curator-3"));
        Assert.Equal(CampaignOutcome.Done, (await world.ExportDecisions.ApproveAsync(approves, request, Digest, Token)).Outcome);
        _ = await SealAsync(world, CustodyAuthor.System);
        Assert.Equal(ExportRunOutcome.Ready, (await world.ExportRuns.ProduceAsync(1, await SendAsync(world, request), Digests, Versions, Token)).Outcome);
        return request;
    }

    // The set is read inside the transaction of the delivery: the write commits there, once, and the delivery that runs again finds it done.
    private static ExportDelivery Meanwhile(Func<Task> write)
    {
        var written = false;
        return Delivery with
        {
            Selection = facts =>
            {
                if (!written)
                {
                    written = true;
                    Task.Run(write, Token).GetAwaiter().GetResult();
                }

                return Delivery.Selection(facts);
            },
        };
    }

    private static async Task<string> KeptAsync(ContentWorld world) => (string)(await world.AsSuperuserInDomainAsync(1, Kept))!;
}
