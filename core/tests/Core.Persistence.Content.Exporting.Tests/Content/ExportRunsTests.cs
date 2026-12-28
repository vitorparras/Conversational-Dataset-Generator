using Core.Ingestion.Contracts.Dating;
using Core.Persistence.Content;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Custody;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Reversal;
using Npgsql;
using static Core.Persistence.Tests.Content.SeededExportRequests;
using static Core.Persistence.Tests.Content.SeededExportRuns;

namespace Core.Persistence.Tests.Content;

/// <summary>Who asked for an export sends it to be produced while the approval holds, and the production closes once, with its event, only over a whole chain, a seal that reaches the approval and the set approved.</summary>
[Trait("Category", "Database")]
public sealed class ExportRunsTests
{
    private const string Another = "abcdef0123456789abcdef0123456789abcdef0123456789abcdef0123456789";

    private const string Kept =
        "SELECT coalesce((SELECT string_agg(state || coalesce(':' || stopped_at, ''), ',' ORDER BY id) FROM content.export_run), 'none') || '|' "
        + "|| (SELECT count(*) FROM public.custody_event WHERE step IN ('export_produced', 'export_blocked'))";

    private const string References = "SELECT string_agg(reference, ' ' ORDER BY sequence) FROM public.custody_event WHERE step IN ('export_produced', 'export_blocked')";

    // Starts from the event of each production and reaches the others by the number of the request alone.
    private const string Linked =
        "SELECT string_agg(concat_ws('|', split_part(made.reference, ';', 1), split_part(made.reference, ';', 2), asked.reference, 'por=' || asked.actor_person_id, "
        + "substring(decided.reference FROM 'pediu=[0-9]+'), 'aprovou=' || decided.actor_person_id), ' ' ORDER BY made.sequence) "
        + "FROM public.custody_event made "
        + "JOIN public.custody_event asked ON asked.item_kind = made.item_kind AND asked.item_id = made.item_id AND asked.step = 'export_requested' "
        + "JOIN public.custody_event decided ON decided.item_kind = made.item_kind AND decided.item_id = made.item_id AND decided.step = 'export_approved' "
        + "WHERE made.step = 'export_produced'";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task OnlyWhoAskedSendsTheExportToBeProduced()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ApprovedAsync(world);
        var approver = await world.PersonAsync("zqx-curator-2");

        ExportRunAsk[] refused =
        [
            await world.ExportRuns.AskAsync(new CampaignAct(1, approver), request, Token),
            await world.ExportRuns.AskAsync(new CampaignAct(1, 1), request, Token),
            await world.ExportRuns.AskAsync(new CampaignAct(2, Curator), request, Token),
            await world.ExportRuns.AskAsync(new CampaignAct(1, Curator), request + 1000, Token),
        ];

        Assert.All(refused, one => Assert.Equal(new ExportRunAsk(ExportRunAskOutcome.NotOfThisPerson), one));
        Assert.Equal("none|0", await KeptAsync(world));
    }

    [DatabaseFact]
    public async Task WhoAskedAndNoLongerCuratesDoesNotSendIt()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ApprovedAsync(world);
        await SeededGrants.RevokeAsync(world.Database, Curator, "zqx-domain-a");

        var asked = await world.ExportRuns.AskAsync(new CampaignAct(1, Curator), request, Token);

        Assert.Equal((ExportRunAskOutcome.NotOfThisPerson, "none|0"), (asked.Outcome, await KeptAsync(world)));
    }

    [DatabaseFact]
    public async Task PrivilegeTheDatabaseLacksIsNotTakenForLeavingTheCuration()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ApprovedAsync(world);
        await world.Database.RunAsOwnerAsync("REVOKE INSERT ON content.export_run FROM app");

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.ExportRuns.AskAsync(new CampaignAct(1, Curator), request, Token));

        Assert.Equal((PostgresErrorCodes.InsufficientPrivilege, "none|0"), (refused.SqlState, await KeptAsync(world)));
    }

    [DatabaseFact]
    public async Task WithoutAnApprovalThatHoldsNothingIsProduced()
    {
        await using var world = await ContentWorld.CreateAsync();
        var act = new CampaignAct(1, Curator);
        var approved = await ApprovedAsync(world);
        var campaign = (long)(await world.AsSuperuserInDomainAsync(1, "SELECT max(id) FROM content.campaign"))!;
        var (waiting, refused) = (await AskOfAsync(world, campaign), await AskOfAsync(world, campaign));
        _ = await world.ExportDecisions.RefuseAsync(new CampaignAct(1, await world.PersonAsync("zqx-curator-2")), refused, ExportRefusalReason.Other, Token);
        await ExpireAsync(world);

        var outcomes = new[]
        {
            (await world.ExportRuns.AskAsync(act, waiting, Token)).Outcome,
            (await world.ExportRuns.AskAsync(act, refused, Token)).Outcome,
            (await world.ExportRuns.AskAsync(act, approved, Token)).Outcome,
        };

        Assert.All(outcomes, one => Assert.Equal(ExportRunAskOutcome.NotApproved, one));
        Assert.Equal("none|0", await KeptAsync(world));
    }

    [DatabaseFact]
    public async Task TwoSentAtTheSameTimeAreOneProduction()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ApprovedAsync(world);
        var act = new CampaignAct(1, Curator);

        var both = await Task.WhenAll(world.ExportRuns.AskAsync(act, request, Token), world.ExportRuns.AskAsync(act, request, Token));

        Assert.Equal((ExportRunAskOutcome.Asked, both[0], "queued|0"), (both[0].Outcome, both[1], await KeptAsync(world)));
    }

    [DatabaseFact]
    public async Task ProductionThatClosesWhileItIsSentAgainIsNotAnsweredAsOpen()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ApprovedAsync(world);
        var first = await SendAsync(world, request);
        await world.Database.ExecuteAsSuperuserAsync(
            "CREATE FUNCTION public.zqx_waits() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $f$ "
            + "BEGIN PERFORM pg_advisory_xact_lock(4711); RETURN NULL; END $f$; "
            + "CREATE TRIGGER zqx_waits AFTER INSERT ON content.export_run FOR EACH STATEMENT EXECUTE FUNCTION public.zqx_waits()");
        await using var holder = await Sql.OpenAsync(world.Database.OwnerConnectionString);
        await using var held = await holder.BeginTransactionAsync(Token);
        await using var hold = new NpgsqlCommand("SELECT pg_advisory_xact_lock(4711)", holder, held);
        _ = await hold.ExecuteNonQueryAsync(Token);

        var sending = world.ExportRuns.AskAsync(new CampaignAct(1, Curator), request, Token);
        await Contention.UntilSomeoneWaitsAsync(world, 1, sending);
        _ = await world.ExportRuns.BlockAsync(1, first, ExportRunCheck.Seal, Versions, Token);
        await held.CommitAsync(Token);
        var second = await sending;

        Assert.NotEqual(first, second.Run);
        Assert.Equal((ExportRunAskOutcome.Asked, "blocked:2,queued|1"), (second.Outcome, await KeptAsync(world)));
    }

    [DatabaseFact]
    public async Task ProductionThatIsNotOpenIsNeverSaidToGoOn()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ApprovedAsync(world);
        _ = await SealAsync(world, CustodyAuthor.System);
        var run = await SendAsync(world, request);

        var elsewhere = await world.ExportRuns.CheckAsync(2, run, Digest, Token);
        var open = await world.ExportRuns.CheckAsync(1, run, Digest, Token);
        _ = await world.ExportRuns.ProduceAsync(1, run, Digests, Versions, Token);
        var closed = await world.ExportRuns.CheckAsync(1, run, Digest, Token);

        Assert.Equal((ExportRunOutcome.NotOpen, null, ExportRunOutcome.NotOpen), (elsewhere?.Outcome, open, closed?.Outcome));
    }

    [DatabaseFact]
    public async Task ProductionOfADomainNeverShowsInAnother()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ApprovedAsync(world);
        _ = await SealAsync(world, CustodyAuthor.System);
        var run = await SendAsync(world, request);
        const string Rows = "SELECT count(*) FROM content.export_run";

        var elsewhere = await world.ExportRuns.ProduceAsync(2, run, Digests, Versions, Token);

        Assert.Equal((ExportRunOutcome.NotOpen, "queued|0"), (elsewhere.Outcome, await KeptAsync(world)));
        Assert.Equal(
            (1L, 0L, 0L),
            (await world.InDomainAsync(ContentActor.Person(Curator), 1, Rows), await world.InDomainAsync(ContentActor.Person(Curator), 2, Rows), await world.InDomainAsync(ContentActor.Person(1), 1, Rows)));
    }

    [DatabaseFact]
    public async Task LastProductionIsReadAsItEndedByWhoCuratesTheDomainAlone()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ApprovedAsync(world);
        var act = new CampaignAct(1, Curator);
        var none = await world.ExportRuns.LastAsync(act, request, Token);
        var stopped = await SendAsync(world, request);
        var open = await world.ExportRuns.LastAsync(act, request, Token);
        _ = await world.ExportRuns.BlockAsync(1, stopped, ExportRunCheck.Seal, Versions, Token);
        var blocked = await world.ExportRuns.LastAsync(act, request, Token);
        var seal = await SealAsync(world, CustodyAuthor.System);
        var made = await SendAsync(world, request);
        _ = await world.ExportRuns.ProduceAsync(1, made, Digests, Versions, Token);

        var ready = await world.ExportRuns.LastAsync(act, request, Token);

        Assert.Null(none);
        Assert.Equal(new ExportRunStanding(stopped, null, null, null, null), open);
        Assert.Equal((stopped, true, ExportRunCheck.Seal, null), (blocked!.Id, blocked.EndedAt is not null, blocked.StoppedAt, blocked.Content));
        Assert.Equal((made, true, null, Digests.Content, seal), (ready!.Id, ready.EndedAt is not null, ready.StoppedAt, ready.Content, ready.Seal));
        Assert.Null(await world.ExportRuns.LastAsync(act with { DomainId = 2 }, request, Token));
        Assert.Null(await world.ExportRuns.LastAsync(act with { PersonId = 1 }, request, Token));
        Assert.Null(await world.ExportRuns.LastAsync(act, request + 1, Token));
    }

    [DatabaseFact]
    public async Task BrokenChainProducesNothing()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ApprovedAsync(world);
        _ = await SealAsync(world, CustodyAuthor.System);
        var run = await SendAsync(world, request);
        await world.Database.ExecuteAsSuperuserAsync(
            "ALTER TABLE public.custody_event DISABLE TRIGGER custody_event_never_changed; UPDATE public.custody_event SET occurred_at = occurred_at - interval '1 second' WHERE sequence = 1; "
            + "ALTER TABLE public.custody_event ENABLE ALWAYS TRIGGER custody_event_never_changed");

        var stopped = await world.ExportRuns.CheckAsync(1, run, Digest, Token);
        var produced = await world.ExportRuns.ProduceAsync(1, run, Digests, Versions, Token);
        var blocked = await world.ExportRuns.BlockAsync(1, run, ExportRunCheck.Request, Versions, Token);
        var asked = await world.ExportRuns.AskAsync(new CampaignAct(1, Curator), request, Token);

        Assert.Equal((ExportRunCheck.Chain, ExportRunAskOutcome.ChainBroken), (stopped?.StoppedAt, asked.Outcome));
        Assert.All([produced, blocked], one => Assert.Equal((ExportRunOutcome.NotRecorded, CustodyOutcome.ChainBroken), (one.Outcome, one.Refusal?.Outcome)));
        Assert.Equal("queued|0", await KeptAsync(world));
    }

    [DatabaseFact]
    public async Task SealBeforeTheApprovalIsNotEnough()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await SealAsync(world, CustodyAuthor.System);
        var run = await SendAsync(world, await ApprovedAsync(world));

        var stopped = await world.ExportRuns.CheckAsync(1, run, Digest, Token);
        var produced = await world.ExportRuns.ProduceAsync(1, run, Digests, Versions, Token);

        Assert.Equal((ExportRunCheck.Seal, new ExportRunResult(ExportRunOutcome.Blocked) { StoppedAt = ExportRunCheck.Seal }), (stopped?.StoppedAt, produced));
        Assert.Equal("blocked:2|1", await KeptAsync(world));
        Assert.Equal($"producao={run};conferencia=2;nucleo=0.1.0;sanitizacao={Versions.Sanitization}", await world.ScalarAsync(References));
    }

    [DatabaseFact]
    public async Task SetOtherThanTheOneApprovedStopsAtTheRequest()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ApprovedAsync(world);
        var seal = await SealAsync(world, CustodyAuthor.System);
        var run = await SendAsync(world, request);

        var (same, other) = (await world.ExportRuns.CheckAsync(1, run, Digest, Token), await world.ExportRuns.CheckAsync(1, run, Another, Token));
        var produced = await world.ExportRuns.ProduceAsync(1, run, Digests with { Selection = _ => Another }, Versions, Token);

        Assert.Equal((null, ExportRunCheck.Request, ExportRunOutcome.Blocked, ExportRunCheck.Request), (same, other?.StoppedAt, produced.Outcome, produced.StoppedAt));
        Assert.Equal($"producao={run};conferencia=3;selo={seal};nucleo=0.1.0;sanitizacao={Versions.Sanitization}", await world.ScalarAsync(References));
    }

    [DatabaseFact]
    public async Task ItemEmptiedAsTheProductionClosesBlocksIt()
    {
        await using var world = await ContentWorld.CreateAsync();
        var item = await world.Writer.AddPseudonymizedItemAsync(1, PseudonymizedTexts.Holding(PseudonymizedTexts.Draw(1)), Token);
        var request = await ApprovedAsync(world);
        _ = await SealAsync(world, CustodyAuthor.System);
        var run = await SendAsync(world, request);
        var digests = Digests with { Selection = facts => Assert.Single(facts.Items).Standing.Emptied ? Another : Digest };
        await world.Database.ExecuteAsSuperuserAsync(
            "CREATE FUNCTION public.a_zqx_waits() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $f$ "
            + "BEGIN PERFORM pg_advisory_xact_lock(4711); RETURN NEW; END $f$; "
            + "CREATE TRIGGER a_zqx_waits BEFORE UPDATE ON content.export_run FOR EACH ROW EXECUTE FUNCTION public.a_zqx_waits()");
        await using var holder = await Sql.OpenAsync(world.Database.OwnerConnectionString);
        await using var held = await holder.BeginTransactionAsync(Token);
        await using var hold = new NpgsqlCommand("SELECT pg_advisory_xact_lock(4711)", holder, held);
        _ = await hold.ExecuteNonQueryAsync(Token);

        var closing = world.ExportRuns.ProduceAsync(1, run, digests, Versions, Token);
        await Contention.UntilSomeoneWaitsAsync(world, 1, closing);
        var emptied = await world.Emptier.EmptyAsync(new ItemEmptying(ContentActor.Person(Curator), 1, item, EmptyingMotive.ContractRequirement, "PROT-2026/0042"), Token);
        await held.CommitAsync(Token);
        var produced = await closing;

        Assert.Equal(
            (EmptyingOutcome.Emptied, ExportRunOutcome.Blocked, ExportRunCheck.Request, "blocked:3|1"), (emptied.Outcome, produced.Outcome, produced.StoppedAt, await KeptAsync(world)));
    }

    [DatabaseFact]
    public async Task ApprovalThatRunsOutDuringTheProductionStopsIt()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ApprovedAsync(world);
        _ = await SealAsync(world, CustodyAuthor.System);
        var run = await SendAsync(world, request);
        await ExpireAsync(world);

        var stopped = await world.ExportRuns.CheckAsync(1, run, Digest, Token);
        var produced = await world.ExportRuns.ProduceAsync(1, run, Digests, Versions, Token);

        Assert.Equal((ExportRunCheck.Request, ExportRunCheck.Request, "blocked:3|1"), (stopped?.StoppedAt, produced.StoppedAt, await KeptAsync(world)));
    }

    [DatabaseFact]
    public async Task ApprovalThatRunsOutBetweenTheCheckAndTheClosingBlocksIt()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ApprovedAsync(world);
        _ = await SealAsync(world, CustodyAuthor.System);
        var run = await SendAsync(world, request);
        await CloseOnlyAfterTheApprovalAsync(world);
        await ExpireAsync(world, seconds: 3);

        var produced = await world.ExportRuns.ProduceAsync(1, run, Digests, Versions, Token);

        Assert.Equal((new ExportRunResult(ExportRunOutcome.Blocked) { StoppedAt = ExportRunCheck.Request }, "blocked:3|1"), (produced, await KeptAsync(world)));
    }

    [DatabaseFact]
    public async Task OldestOpenProductionOfTheDomainIsTheNextToBeMade()
    {
        await using var world = await ContentWorld.CreateAsync();
        var first = await ApprovedAsync(world);
        var run = await SendAsync(world, first);

        var next = await world.ExportRuns.NextAsync(1, Token);
        var elsewhere = await world.ExportRuns.NextAsync(2, Token);
        _ = await world.ExportRuns.BlockAsync(1, run, ExportRunCheck.Residue, Versions, Token);
        var again = await SendAsync(world, first);
        var later = await world.ExportRuns.NextAsync(1, Token);
        _ = await world.ExportRuns.BlockAsync(1, again, ExportRunCheck.Residue, Versions, Token);

        Assert.Equal((new OpenExportRun(run, first), null, new OpenExportRun(again, first)), (next, elsewhere, later));
        Assert.Null(await world.ExportRuns.NextAsync(1, Token));
    }

    [DatabaseFact]
    public async Task ProducedDomainNeverGetsASecondShift()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await world.DateShifts.EstablishAsync(ContentActor.Of(SystemWork.Taxonomy), 1, Token);
        var request = await ApprovedAsync(world);
        _ = await SealAsync(world, CustodyAuthor.System);
        _ = await world.ExportRuns.BlockAsync(1, await SendAsync(world, request), ExportRunCheck.Residue, Versions, Token);
        await LoseTheShiftAsync(world);
        var drawnAgain = await world.DateShifts.EstablishAsync(ContentActor.Of(SystemWork.Taxonomy), 1, Token);
        _ = await world.ExportRuns.ProduceAsync(1, await SendAsync(world, request), Digests, Versions, Token);
        await LoseTheShiftAsync(world);

        var after = await world.DateShifts.EstablishAsync(ContentActor.Of(SystemWork.Taxonomy), 1, Token);

        Assert.Equal((DateShiftOutcome.Kept, DateShiftOutcome.Lost, null), (drawnAgain.Outcome, after.Outcome, after.Shift));
        Assert.Equal(0L, await world.AsSuperuserInDomainAsync(1, "SELECT count(*) FROM content.date_shift"));
    }

    [DatabaseFact]
    public async Task TwoRunsAreTwoEvents()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ApprovedAsync(world);
        _ = await SealAsync(world, CustodyAuthor.System);

        var first = await SendAsync(world, request);
        var closed = await world.ExportRuns.ProduceAsync(1, first, Digests, Versions, Token);
        var again = await world.ExportRuns.ProduceAsync(1, first, Digests, Versions, Token);
        var second = await SendAsync(world, request);
        var repeated = await world.ExportRuns.ProduceAsync(1, second, Digests, Versions, Token);

        Assert.NotEqual(first, second);
        Assert.Equal((ExportRunOutcome.Ready, ExportRunOutcome.NotOpen, ExportRunOutcome.Ready), (closed.Outcome, again.Outcome, repeated.Outcome));
        Assert.Equal("ready,ready|2", await KeptAsync(world));
    }

    [DatabaseFact]
    public async Task EventOfAProductionLeadsToWhoAskedToTheSetAndToWhoApproved()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ApprovedAsync(world);
        var second = await world.PersonAsync("zqx-curator-2");
        var campaign = (long)(await world.AsSuperuserInDomainAsync(1, "SELECT max(id) FROM content.campaign"))!;
        var other = await ApprovedTheOtherWayAsync(world, campaign, second);
        _ = await SealAsync(world, CustodyAuthor.System);

        var first = await ProducedAsync(world, Curator, request, Digests);
        var between = await ProducedAsync(world, second, other, new ExportRunDigests(_ => Another, Digest));
        var again = await ProducedAsync(world, Curator, request, Digests with { Content = Another });

        var (ofTheRequest, ofTheOther) = ($"campanha={campaign};itens=12;fora=5;conjunto={Digest}", $"campanha={campaign};itens=12;fora=4;conjunto={Another}");
        Assert.NotEqual(Curator, second);
        Assert.Equal(
            $"producao={first.Run}|conteudo={Digests.Content}|{ofTheRequest}|por={Curator}|pediu={Curator}|aprovou={second} "
            + $"producao={between.Run}|conteudo={Digest}|{ofTheOther}|por={second}|pediu={second}|aprovou={Curator} "
            + $"producao={again.Run}|conteudo={Another}|{ofTheRequest}|por={Curator}|pediu={Curator}|aprovou={second}",
            await world.ScalarAsync(Linked));
        var instants = (DateTime[])(await world.ScalarAsync("SELECT array_agg(occurred_at ORDER BY sequence) FROM public.custody_event WHERE step = 'export_produced'"))!;
        Assert.Collection(
            instants,
            at => Assert.InRange(at, first.Before, first.After),
            at => Assert.InRange(at, between.Before, between.After),
            at => Assert.InRange(at, again.Before, again.After));
    }

    [DatabaseFact]
    public async Task EventsOfTheRequestAndOfItsApprovalSayWhenEachWasMade()
    {
        await using var world = await ContentWorld.CreateAsync();
        var campaign = await ClosedCampaignAsync(world);
        var second = new CampaignAct(1, await ReversalAsks.SecondCuratorAsync(world));
        var before = await NowAsync(world);
        var request = await AskOfAsync(world, campaign);
        var asked = await NowAsync(world);
        await CheckAsync(world, request);

        Assert.Equal(CampaignOutcome.Done, (await world.ExportDecisions.ApproveAsync(second, request, Digest, Token)).Outcome);
        var approved = await NowAsync(world);

        var instants = (DateTime[])(await world.ScalarAsync(
            "SELECT array_agg(occurred_at ORDER BY sequence) FROM public.custody_event WHERE item_kind = 'export_request' AND step IN ('export_requested', 'export_approved')"))!;
        Assert.Collection(instants, at => Assert.InRange(at, before, asked), at => Assert.InRange(at, asked, approved));
    }

    [DatabaseFact]
    public async Task EventCarriesNoTextNorPerson()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ApprovedAsync(world);
        var seal = await SealAsync(world, CustodyAuthor.System);
        var run = await SendAsync(world, request);

        _ = await world.ExportRuns.ProduceAsync(1, run, Digests, Versions, Token);

        Assert.Equal($"producao={run};conteudo={Digests.Content};selo={seal};nucleo=0.1.0;sanitizacao={Versions.Sanitization}", await world.ScalarAsync(References));
        Assert.Equal(
            $"export_request/{request}/true",
            await world.ScalarAsync("SELECT item_kind || '/' || item_id || '/' || (actor_system AND actor_person_id IS NULL) FROM public.custody_event WHERE step = 'export_produced'"));
        Assert.Equal(0L, await world.ScalarAsync("SELECT count(*) FROM public.custody_event e WHERE to_jsonb(e)::text LIKE '%zqx-destino%' OR to_jsonb(e)::text LIKE '%zqx-contrato%'"));
    }

    [DatabaseFact]
    public async Task ProductionWhoseEventIsRefusedAtTheCommitIsStillOpen()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ApprovedAsync(world);
        _ = await SealAsync(world, CustodyAuthor.System);
        var run = await SendAsync(world, request);
        await ReversalReveals.RefuseAtTheCommitAsync(world, "export_produced", "40001");

        var produced = await world.ExportRuns.ProduceAsync(1, run, Digests, Versions, Token);

        Assert.Equal((ExportRunOutcome.NotRecorded, CustodyOutcome.Conflict, "queued|0"), (produced.Outcome, produced.Refusal?.Outcome, await KeptAsync(world)));
    }

    private static async Task<string> KeptAsync(ContentWorld world) => (string)(await world.AsSuperuserInDomainAsync(1, Kept))!;

    /// <summary>Asks for another set of the campaign by the person given, has the first curator approve it, and answers the request.</summary>
    private static async Task<long> ApprovedTheOtherWayAsync(ContentWorld world, long campaign, long person)
    {
        var draft = Draft(campaign);
        var another = draft with { Digest = Another, Counts = draft.Counts with { LeftOut = new Dictionary<string, int> { ["zqx-restrito"] = 4 } } };
        Assert.Equal(CampaignOutcome.Done, (await world.ExportRequests.AskAsync(new CampaignAct(1, person), another, Token)).Outcome);
        var request = (long)(await world.AsSuperuserInDomainAsync(1, "SELECT max(id) FROM content.export_request"))!;
        await CheckAsync(world, request);
        Assert.Equal(CampaignOutcome.Done, (await world.ExportDecisions.ApproveAsync(new CampaignAct(1, Curator), request, Another, Token)).Outcome);
        return request;
    }

    /// <summary>Sends the export and produces it, and answers the production with the clock of the database before and after it.</summary>
    private static async Task<(long Run, DateTime Before, DateTime After)> ProducedAsync(ContentWorld world, long person, long request, ExportRunDigests digests)
    {
        var run = (await world.ExportRuns.AskAsync(new CampaignAct(1, person), request, Token)).Run!.Value;
        var before = await NowAsync(world);
        Assert.Equal(ExportRunOutcome.Ready, (await world.ExportRuns.ProduceAsync(1, run, digests, Versions, Token)).Outcome);
        return (run, before, await NowAsync(world));
    }

    private static async Task<DateTime> NowAsync(ContentWorld world) => (DateTime)(await world.ScalarAsync("SELECT clock_timestamp()"))!;

    /// <summary>Takes the shift of the first domain away, as a restore of another copy would.</summary>
    private static Task LoseTheShiftAsync(ContentWorld world) =>
        world.Database.ExecuteAsSuperuserAsync(
            "ALTER TABLE content.date_shift DISABLE TRIGGER date_shift_is_never_removed; DELETE FROM content.date_shift; "
            + "ALTER TABLE content.date_shift ENABLE ALWAYS TRIGGER date_shift_is_never_removed");
}
