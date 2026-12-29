using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Tampering;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Reversal;
using Npgsql;
using static Core.Persistence.Tests.Content.SeededExportRequests;
using static Core.Persistence.Tests.Content.SeededExportRuns;

namespace Core.Persistence.Tests.Content;

/// <summary>A break of the chain recorded as tampering keeps every domain from exporting until who curates each one, other than who recorded it, decides that it exports again.</summary>
[Trait("Category", "Database")]
public sealed class ExportTamperingTests
{
    private const string Report = "zqx-laudo/1";
    private const string Decision = "zqx-decisao/1";

    private const string Runs =
        "SELECT coalesce((SELECT string_agg(state || coalesce(':' || stopped_at, ''), ',' ORDER BY id) FROM content.export_run), 'none') || '|' "
        + "|| (SELECT count(*) FROM public.custody_event WHERE step IN ('export_produced', 'export_blocked'))";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task TamperingStopsEveryDomainAndEachDecisionFreesItsOwnAlone()
    {
        await using var world = await ContentWorld.CreateAsync();
        var run = await QueuedAsync(world);
        var records = RecordsOf(world);
        var seen = await RecordedAsync(world, await AdministratorAsync(world));

        var stoppedInBoth = (await records.PendingAsync(1, Token), await records.PendingAsync(2, Token));
        var other = await records.DecideAsync(2, Curator, seen, Decision, Token);
        var stillStopped = await world.ExportRuns.CheckAsync(1, run, Digest, Token);
        var freed = await records.PendingAsync(2, Token);
        var own = await records.DecideAsync(1, Curator, seen, Decision, Token);
        var decided = await ReversalAsks.LastEventAsync(world);
        var checkedAgain = await world.ExportRuns.CheckAsync(1, run, Digest, Token);

        Assert.Equal((seen, Report, seen, Report), (stoppedInBoth.Item1!.Sequence, stoppedInBoth.Item1.Document, stoppedInBoth.Item2!.Sequence, stoppedInBoth.Item2.Document));
        Assert.Equal((TamperingOutcome.Recorded, TamperingOutcome.Recorded), (other, own));
        Assert.Equal((ExportRunCheck.Chain, null, null), (stillStopped?.StoppedAt, freed, checkedAgain));
        Assert.Null(await records.PendingAsync(1, Token));
        Assert.Equal($"domain|1|tampering_decided|administrative_act|{Decision}|{Curator}", decided);
    }

    [DatabaseFact]
    public async Task RecordTakesTheDocumentAloneWithNoRestoreInTheChain()
    {
        await using var world = await ContentWorld.CreateAsync();
        var administrator = await AdministratorAsync(world);

        var recorded = await RecordsOf(world).RecordAsync(administrator, Report, Token);

        Assert.Equal((TamperingOutcome.Recorded, 0L), (recorded, await world.ScalarAsync("SELECT count(*) FROM public.custody_event WHERE step = 'restored'")));
        Assert.Equal($"custody_chain|0|tampering_recorded|administrative_act|{Report}|{administrator}", await ReversalAsks.LastEventAsync(world));
    }

    [DatabaseFact]
    public async Task ProductionUnderWayWaitsAndIsMadeWholeAfterTheDecision()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ApprovedAsync(world);
        _ = await SealAsync(world, CustodyAuthor.System);
        var run = await SendAsync(world, request);
        var seen = await RecordedAsync(world, await AdministratorAsync(world));

        var produced = await world.ExportRuns.ProduceAsync(1, run, Digests, Versions, Token);
        var blocked = await world.ExportRuns.BlockAsync(1, run, ExportRunCheck.Request, Versions, Token);
        var asked = await world.ExportRuns.AskAsync(new CampaignAct(1, Curator), request, Token);
        var waiting = await RunsOf(world);
        Assert.Equal(TamperingOutcome.Recorded, await RecordsOf(world).DecideAsync(1, Curator, seen, Decision, Token));
        var made = await world.ExportRuns.ProduceAsync(1, run, Digests, Versions, Token);

        Assert.All([produced, blocked], one => Assert.Equal((ExportRunOutcome.NotRecorded, CustodyOutcome.ChainBroken), (one.Outcome, one.Refusal?.Outcome)));
        Assert.Equal((ExportRunAskOutcome.ChainBroken, "queued|0"), (asked.Outcome, waiting));
        Assert.Equal((ExportRunOutcome.Ready, "ready|1"), (made.Outcome, await RunsOf(world)));
    }

    [DatabaseFact]
    public async Task ApprovalThatRanOutWhileItWaitedStopsTheProductionAfterTheDecision()
    {
        await using var world = await ContentWorld.CreateAsync();
        var run = await QueuedAsync(world);
        var seen = await RecordedAsync(world, await AdministratorAsync(world));
        await ExpireAsync(world);

        var decided = await RecordsOf(world).DecideAsync(1, Curator, seen, Decision, Token);
        var made = await world.ExportRuns.ProduceAsync(1, run, Digests, Versions, Token);

        Assert.Equal((TamperingOutcome.Recorded, ExportRunOutcome.Blocked, ExportRunCheck.Request), (decided, made.Outcome, made.StoppedAt));
    }

    [DatabaseFact]
    public async Task WhoRecordedItDoesNotDecideEvenAfterLeavingTheAdministration()
    {
        await using var world = await ContentWorld.CreateAsync();
        var first = await AdministratorAsync(world);
        _ = await RecordedAsync(world, first);
        var seen = await RecordedAsync(world, await AdministratorAsync(world, "zqx-admin-2"), "zqx-laudo/2");
        await world.Database.RunAsOwnerAsync([$"UPDATE public.person SET function_name = 'Curadoria do acervo' WHERE id = {first}", .. SeededGrants.FollowingTheRegistry]);

        var decided = await RecordsOf(world).DecideAsync(1, first, seen, Decision, Token);
        var refused = await RefusedAsync(world, first, "'domain', 1, 'tampering_decided'");
        var another = await RecordsOf(world).DecideAsync(1, Curator, seen, Decision, Token);

        Assert.Equal((TamperingOutcome.SamePerson, TamperingOutcome.Recorded), (decided, another));
        Assert.Equal(("CE007", "tampering_by_another"), (refused.SqlState, refused.ConstraintName));
    }

    [DatabaseFact]
    public async Task OnlyTheAdministrationRecordsAndOnlyWhoCuratesTheDomainDecides()
    {
        await using var world = await ContentWorld.CreateAsync();
        var records = RecordsOf(world);
        var administrator = await AdministratorAsync(world);
        var inactive = await AdministratorAsync(world, "zqx-admin-2");
        await world.Database.RunAsOwnerAsync($"UPDATE public.person SET active = false WHERE id = {inactive}");

        TamperingOutcome[] recorded = [await records.RecordAsync(Curator, Report, Token), await records.RecordAsync(1, Report, Token), await records.RecordAsync(inactive, Report, Token)];
        var refusedRecord = await RefusedAsync(world, Curator, "'custody_chain', 0, 'tampering_recorded'");
        var seen = await RecordedAsync(world, administrator);
        await SeededGrants.RevokeAsync(world.Database, Curator, "zqx-domain-b");
        TamperingOutcome[] decided =
        [
            await records.DecideAsync(1, administrator, seen, Decision, Token), await records.DecideAsync(1, 1, seen, Decision, Token), await records.DecideAsync(2, Curator, seen, Decision, Token),
        ];
        var refusedDecision = await RefusedAsync(world, 1, "'domain', 1, 'tampering_decided'");

        Assert.All([.. recorded, .. decided], one => Assert.Equal(TamperingOutcome.WithoutFunction, one));
        Assert.All([refusedRecord, refusedDecision], one => Assert.Equal(("CE007", "tampering_function"), (one.SqlState, one.ConstraintName)));
    }

    [DatabaseFact]
    public async Task DecisionIsOnTheLastTamperingReadAndOnlyOnce()
    {
        await using var world = await ContentWorld.CreateAsync();
        var records = RecordsOf(world);
        var administrator = await AdministratorAsync(world);

        var none = await records.DecideAsync(1, Curator, 1, Decision, Token);
        var refused = await RefusedAsync(world, Curator, "'domain', 1, 'tampering_decided'");
        var first = await RecordedAsync(world, administrator);
        var last = await RecordedAsync(world, administrator, "zqx-laudo/2");
        var aboutAnItem = await RefusedAsync(world, Curator, "'item_text', 1, 'tampering_decided'");
        var newer = await records.DecideAsync(1, Curator, first, Decision, Token);
        var decided = await records.DecideAsync(1, Curator, last, Decision, Token);
        var again = await records.DecideAsync(1, Curator, last, Decision, Token);

        Assert.Equal((TamperingOutcome.NothingPending, TamperingOutcome.Newer, TamperingOutcome.Recorded, TamperingOutcome.NothingPending), (none, newer, decided, again));
        Assert.Equal(("CE007", "tampering_pending"), (refused.SqlState, refused.ConstraintName));
        Assert.Equal((PostgresErrorCodes.CheckViolation, "custody_event_tampering_shape"), (aboutAnItem.SqlState, aboutAnItem.ConstraintName));
        _ = await RecordedAsync(world, administrator, "zqx-laudo/3");
        Assert.NotNull(await records.PendingAsync(1, Token));
    }

    [DatabaseFact]
    public async Task ChainStillBrokenTakesNoRecord()
    {
        await using var world = await ContentWorld.CreateAsync();
        var administrator = await AdministratorAsync(world);
        await world.BreakTheChainAsync();

        Assert.Equal(TamperingOutcome.NotRecorded, await RecordsOf(world).RecordAsync(administrator, Report, Token));
        Assert.Null(await RecordsOf(world).PendingAsync(1, Token));
    }

    [DatabaseFact]
    public async Task SameDocumentIsNotRecordedAgainWhileADomainHasYetToDecide()
    {
        await using var world = await ContentWorld.CreateAsync();
        var records = RecordsOf(world);
        var administrator = await AdministratorAsync(world);
        var seen = await RecordedAsync(world, administrator);

        var repeated = await records.RecordAsync(administrator, Report, Token);
        Assert.Equal(TamperingOutcome.Recorded, await records.DecideAsync(1, Curator, seen, Decision, Token));
        var stillWaiting = await records.RecordAsync(administrator, Report, Token);
        Assert.Equal(TamperingOutcome.Recorded, await records.DecideAsync(2, Curator, seen, Decision, Token));

        Assert.Equal((TamperingOutcome.AlreadyRecorded, TamperingOutcome.AlreadyRecorded), (repeated, stillWaiting));
        Assert.NotEqual(seen, await RecordedAsync(world, administrator));
    }

    [DatabaseFact]
    public async Task OneOfTwoEqualRecordsAtOnceIsRecorded()
    {
        await using var world = await ContentWorld.CreateAsync();
        var administrator = await AdministratorAsync(world);

        // Both name the same document: the one held, still to commit, and the one that waits for it.
        var second = await Contention.WhileHeldAsync(
            world, () => RecordsOf(world).RecordAsync(administrator, Decision, Token), Written(administrator, "'custody_chain', 0, 'tampering_recorded'"), "SELECT 1");

        Assert.Equal((TamperingOutcome.AlreadyRecorded, 1L), (second, await world.ScalarAsync("SELECT count(*) FROM public.custody_event WHERE step = 'tampering_recorded'")));
    }

    [DatabaseFact]
    public async Task TamperingRecordedWhileAProductionClosesKeepsItWaiting()
    {
        await using var world = await ContentWorld.CreateAsync();
        var run = await QueuedAsync(world);
        var administrator = await AdministratorAsync(world);

        var produced = await Contention.WhileHeldAsync(
            world, () => world.ExportRuns.ProduceAsync(1, run, Digests, Versions, Token), Written(administrator, "'custody_chain', 0, 'tampering_recorded'"), "SELECT 1");

        Assert.Equal((ExportRunOutcome.NotRecorded, CustodyOutcome.ChainBroken, "queued|0"), (produced.Outcome, produced.Refusal?.Outcome, await RunsOf(world)));
    }

    [DatabaseFact]
    public async Task OneOfTwoDecisionsAtOnceIsRecorded()
    {
        await using var world = await ContentWorld.CreateAsync();
        var another = await ReversalAsks.SecondCuratorAsync(world);
        var seen = await RecordedAsync(world, await AdministratorAsync(world));

        var second = await Contention.WhileHeldAsync(
            world, () => RecordsOf(world).DecideAsync(1, Curator, seen, Decision, Token), Written(another, "'domain', 1, 'tampering_decided'"), "SELECT 1");

        Assert.Equal((TamperingOutcome.NothingPending, 1L), (second, await world.ScalarAsync("SELECT count(*) FROM public.custody_event WHERE step = 'tampering_decided'")));
    }

    [DatabaseFact]
    public async Task DomainCreatedAfterTheRecordWaitsForTheDecisionOfItsOwnCuration()
    {
        await using var world = await ContentWorld.CreateAsync();
        var seen = await RecordedAsync(world, await AdministratorAsync(world));
        var created = (int)(await world.ScalarAsync("INSERT INTO public.domain (name) VALUES ('zqx-domain-c') RETURNING id"))!;
        await SeededGrants.GrantAsync(world.Database, Curator, "zqx-domain-c", "Curadoria do acervo");
        var records = RecordsOf(world);

        Assert.Equal(TamperingOutcome.Recorded, await records.DecideAsync(1, Curator, seen, Decision, Token));
        var waiting = await records.PendingAsync(created, Token);
        var decided = await records.DecideAsync(created, Curator, seen, Decision, Token);

        Assert.Equal((seen, TamperingOutcome.Recorded), (waiting?.Sequence, decided));
        Assert.Null(await records.PendingAsync(created, Token));
    }

    [DatabaseFact]
    public async Task RequestAskedForAgainAndApprovedIsProducedOnlyAfterTheDecision()
    {
        await using var world = await ContentWorld.CreateAsync();
        var refused = await AskAsync(world);
        var second = new CampaignAct(1, await ReversalAsks.SecondCuratorAsync(world));
        Assert.Equal(CampaignOutcome.Done, (await world.ExportDecisions.RefuseAsync(second, refused, ExportRefusalReason.WrongRecipient, Token)).Outcome);
        var seen = await RecordedAsync(world, await AdministratorAsync(world));

        var again = await AskOfAsync(world, (long)(await world.AsSuperuserInDomainAsync(1, "SELECT max(id) FROM content.campaign"))!);
        await CheckAsync(world, again);
        Assert.Equal(CampaignOutcome.Done, (await world.ExportDecisions.ApproveAsync(second, again, Digest, Token)).Outcome);
        var asked = await world.ExportRuns.AskAsync(new CampaignAct(1, Curator), again, Token);
        Assert.Equal((ExportRunAskOutcome.ChainBroken, "none|0"), (asked.Outcome, await RunsOf(world)));

        Assert.Equal(TamperingOutcome.Recorded, await RecordsOf(world).DecideAsync(1, Curator, seen, Decision, Token));
        _ = await SealAsync(world, CustodyAuthor.System);
        var made = await world.ExportRuns.ProduceAsync(1, await SendAsync(world, again), Digests, Versions, Token);

        Assert.Equal((ExportRunOutcome.Ready, "ready|1"), (made.Outcome, await RunsOf(world)));
    }

    private static TamperingRecords RecordsOf(ContentWorld world) => new(world.DataSource, TimeProvider.System);

    private static async Task<string> RunsOf(ContentWorld world) => (string)(await world.AsSuperuserInDomainAsync(1, Runs))!;

    private static async Task<long> QueuedAsync(ContentWorld world)
    {
        var request = await ApprovedAsync(world);
        _ = await SealAsync(world, CustodyAuthor.System);
        return await SendAsync(world, request);
    }

    private static async Task<long> AdministratorAsync(ContentWorld world, string name = "zqx-admin") =>
        (long)(await world.ScalarAsync("INSERT INTO public.person (name, function_name) VALUES (@name, 'Administração técnica') RETURNING id", ("name", name)))!;

    // Records a tampering and answers its event.
    private static async Task<long> RecordedAsync(ContentWorld world, long administrator, string document = Report)
    {
        Assert.Equal(TamperingOutcome.Recorded, await RecordsOf(world).RecordAsync(administrator, document, Token));
        return (long)(await world.ScalarAsync("SELECT max(sequence) FROM public.custody_event"))!;
    }

    // What the database itself answers to the event, written past the application.
    private static Task<PostgresException> RefusedAsync(ContentWorld world, long person, string item) => Assert.ThrowsAsync<PostgresException>(() => world.Database.RunAsOwnerAsync(Written(person, item)));

    private static string Written(long person, string item) =>
        $"INSERT INTO public.custody_event (actor_person_id, item_kind, item_id, step, reason, reference) VALUES ({person}, {item}, 'administrative_act', '{Decision}')";
}
