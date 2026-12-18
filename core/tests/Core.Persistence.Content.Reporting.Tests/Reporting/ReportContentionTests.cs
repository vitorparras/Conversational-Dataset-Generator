using Core.Persistence.Content;
using Core.Persistence.Content.Reporting;
using Core.Persistence.Tests.Fixtures;
using static Core.Persistence.Tests.Reporting.ReportedWorld;

namespace Core.Persistence.Tests.Reporting;

/// <summary>The queue of the reports while something else happens: the same report sent twice, the same report decided twice, a deadlock while it is decided, and the grant of who reports ending.</summary>
[Trait("Category", "Database")]
public sealed class ReportContentionTests
{
    private const string NoOtherGrant = "SELECT 1";

    private const string GrantOfTheCuration =
        "INSERT INTO public.domain_grant (person_id, domain_id, expires_at, purpose, term_reference, function_name) "
        + "SELECT person_id, 1, now() + interval '30 days', 'zqx-finalidade: os testes', 'zqx-termo/1', 'Curadoria do acervo' FROM public.domain_grant WHERE id = (SELECT max(id) FROM public.domain_grant WHERE revoked_at IS NOT NULL)";

    // A sequence is not undone with the transaction that met the deadlock, so only the first closing meets it.
    private const string DeadlockAtTheFirstClosing =
        "CREATE SEQUENCE public.zqx_closings; CREATE FUNCTION public.zqx_deadlock() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $f$ "
        + "BEGIN IF nextval('public.zqx_closings') = 1 THEN RAISE EXCEPTION 'zqx' USING ERRCODE = '40P01'; END IF; RETURN NEW; END $f$; "
        + "CREATE TRIGGER zqx_deadlock BEFORE UPDATE ON content.personal_data_report FOR EACH ROW EXECUTE FUNCTION public.zqx_deadlock()";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task SameReportSentTwiceAtOnceIsOneReportWithOneEvent()
    {
        await using var world = await ReportedWorld.CreateAsync();
        var request = await RequestAsync(world);
        var first = ReportOutcome.NotRecorded;
        var second = ReportOutcome.NotRecorded;

        await world.TogetherAsync(
            NoOtherGrant, async () => first = await world.Reports.RecordAsync(request, Token), async () => second = await world.Reports.RecordAsync(request, Token));

        Assert.Equal((ReportOutcome.Recorded, ReportOutcome.Recorded, "open"), (first, second, await world.StatesAsync()));
        // The sending that loses spends a number too, so the report kept is not always the first.
        var kept = await world.People.Content.AsSuperuserInDomainAsync(1, "SELECT id FROM content.personal_data_report");
        Assert.Equal($"report|{kept}|report_recorded|administrative_act|item/{world.Item}|{world.People.First}", Assert.Single(await ReportEventsAsync(world)));
    }

    [DatabaseFact]
    public async Task ReportRejectedTwiceAtOnceIsDecidedOnce()
    {
        await using var world = await ReportedWorld.CreateAsync();
        _ = await world.ReportAsync(Two);
        var outcomes = new ReportDecisionOutcome[2];

        await world.TogetherAsync(
            NoOtherGrant,
            async () => outcomes[0] = await world.Reports.RejectAsync(world.People.Curator, 1, 1, Token),
            async () => outcomes[1] = await world.Reports.RejectAsync(world.People.Curator, 1, 1, Token));

        Assert.Equal([ReportDecisionOutcome.Decided, ReportDecisionOutcome.AlreadyDecided], outcomes.Order());
        Assert.Equal($"report|1|report_rejected|administrative_act|item/{world.Item}|{world.People.Curator}", Assert.Single(await world.EventsAsync()));
    }

    [DatabaseFact]
    public async Task DecisionThatMeetsADeadlockIsTriedAgain()
    {
        await using var world = await ReportedWorld.CreateAsync();
        _ = await world.ReportAsync(Two);
        _ = await world.People.Content.AsSuperuserAsync(DeadlockAtTheFirstClosing);

        var outcome = await world.DecideAsync(Rejected(1));

        Assert.Equal((ItemDecisionOutcome.Decided, "rejected"), (outcome, await world.StatesAsync()));
        Assert.Equal($"report|1|report_rejected|administrative_act|item/{world.Item}|{world.People.Curator}", Assert.Single(await world.EventsAsync()));
    }

    [DatabaseTheory]
    [InlineData(NoOtherGrant)]
    [InlineData(GrantOfTheCuration)]
    public async Task WhoNoLongerAnnotatesInTheDomainReportsNothing(string afterTheRevocation)
    {
        await using var world = await ReportedWorld.CreateAsync();
        var request = await RequestAsync(world);
        await world.People.Content.Database.RunAsOwnerAsync(Revocation(world), afterTheRevocation);
        var before = await world.EverythingAsync();

        var outcome = await world.Reports.RecordAsync(request, Token);

        Assert.Equal((ReportOutcome.WithoutGrant, before), (outcome, await world.EverythingAsync()));
    }

    // The writing reads one snapshot: the grant it found valid is the one the policy and the trigger find, and neither refuses what was already allowed.
    [DatabaseTheory]
    [InlineData(NoOtherGrant)]
    [InlineData(GrantOfTheCuration)]
    public async Task GrantThatEndsWhileTheReportIsWrittenDoesNotBreakIt(string afterTheRevocation)
    {
        await using var world = await ReportedWorld.CreateAsync();
        var request = await RequestAsync(world);
        var outcome = ReportOutcome.NotRecorded;

        await world.TogetherAsync($"{Revocation(world)}; {afterTheRevocation}", async () => outcome = await world.Reports.RecordAsync(request, Token));

        Assert.Equal((ReportOutcome.Recorded, "open"), (outcome, await world.StatesAsync()));
        _ = Assert.Single(await ReportEventsAsync(world));
    }

    private static async Task<ReportRequest> RequestAsync(ReportedWorld world) =>
        new(world.People.First, 1, [new(world.Item, 1, Two.Start, Two.End, await world.ClearanceAsync(world.People.First))], ReportMotive.Name);

    private static string Revocation(ReportedWorld world) => $"UPDATE public.domain_grant SET revoked_at = now() WHERE person_id = {world.People.First} AND domain_id = 1";

    private static Task<IReadOnlyList<string>> ReportEventsAsync(ReportedWorld world) => world.People.Content.Database.FirstColumnAsOwnerAsync(
        "SELECT concat_ws('|', item_kind, item_id, step, reason, reference, actor_person_id) FROM public.custody_event WHERE item_kind = 'report' ORDER BY sequence");
}
