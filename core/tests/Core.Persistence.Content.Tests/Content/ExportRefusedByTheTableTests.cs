using Core.Persistence.Content.Campaigning;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Reversal;
using Npgsql;
using static Core.Persistence.Tests.Content.SeededExportRequests;

namespace Core.Persistence.Tests.Content;

/// <summary>What the tables of the export refuse, a campaign not closed in the domain or a second decision, the campaigns say by its name, and nothing is kept.</summary>
[Trait("Category", "Database")]
public sealed class ExportRefusedByTheTableTests
{
    private const string Rows = "SELECT count(*) FROM content.export_request";
    private const string Events = "SELECT count(*) FROM public.custody_event WHERE step = 'export_requested'";
    private const string Decided = "SELECT (SELECT count(*) FROM content.export_decision) || '|' || (SELECT count(*) FROM public.custody_event WHERE step IN ('export_approved', 'export_refused'))";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task CampaignStillOpenIsNotAskedFor()
    {
        await using var world = await ContentWorld.CreateAsync();
        var draft = Draft(await OpenCampaignAsync(world));

        var asked = await world.ExportRequests.AskAsync(new CampaignAct(1, Curator), draft, Token);

        Assert.Equal((CampaignOutcome.NotClosed, 0L, 0L), (asked.Outcome, await world.AsSuperuserInDomainAsync(1, Rows), await world.ScalarAsync(Events)));
    }

    [DatabaseFact]
    public async Task CampaignOfAnotherDomainAnswersAsOneThatDoesNotExist()
    {
        await using var world = await ContentWorld.CreateAsync();
        var closed = await ClosedCampaignAsync(world);

        var ofAnother = await world.ExportRequests.AskAsync(new CampaignAct(2, Curator), Draft(closed), Token);
        var ofNone = await world.ExportRequests.AskAsync(new CampaignAct(2, Curator), Draft(closed + 1000), Token);

        Assert.Equal((CampaignOutcome.NotClosed, CampaignOutcome.NotClosed), (ofAnother.Outcome, ofNone.Outcome));
        Assert.Equal((0L, 0L), (await world.AsSuperuserInDomainAsync(1, Rows), await world.ScalarAsync(Events)));
    }

    // The other decision arrives after this one read the request as waiting, so only the table tells.
    [DatabaseFact]
    public async Task DecisionTheTableRefusesAsTheSecondIsSaidAlreadyDecided()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await AskAsync(world);
        await CheckAsync(world, request);
        var act = new CampaignAct(1, await ReversalAsks.SecondCuratorAsync(world));
        await world.Database.ExecuteAsSuperuserAsync(
            "CREATE FUNCTION public.zqx_second() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $f$ "
            + "BEGIN RAISE EXCEPTION 'zqx' USING ERRCODE = '23505', CONSTRAINT = 'export_decision_once'; END $f$; "
            + "CREATE TRIGGER zqx_second BEFORE INSERT ON content.export_decision FOR EACH ROW EXECUTE FUNCTION public.zqx_second()");

        var approved = await world.ExportDecisions.ApproveAsync(act, request, Digest, Token);

        Assert.Equal((CampaignOutcome.AlreadyDecided, "0|0"), (approved.Outcome, await world.AsSuperuserInDomainAsync(1, Decided)));
    }

    // Each line is what a table refuses, by the name of the constraint, and what the campaigns say of it.
    [DatabaseFact]
    public async Task WhatTheTablesOfTheFindingAndOfTheDeliveryRefuseIsSaidByItsName()
    {
        (string Constraint, CampaignOutcome Said)[] refusals =
        [
            ("export_finding_by_who_approved", CampaignOutcome.NotApprover),
            ("export_delivery_by_who_asked", CampaignOutcome.NotRequester),
            ("export_delivery_approved", CampaignOutcome.NotApproved),
            ("export_delivery_as_produced", CampaignOutcome.Outdated),
            ("export_delivery_once", CampaignOutcome.AlreadyDelivered),
            ("export_delivery_mark_once", CampaignOutcome.MarkTaken),
        ];
        await using var world = await ContentWorld.CreateAsync();
        var writing = new CampaignWriting(world.DataSource, TimeProvider.System);
        var said = new List<(string, CampaignOutcome)>();

        foreach (var (constraint, _) in refusals)
        {
            var refused = new PostgresException("zqx", "ERROR", "ERROR", "CE007", constraintName: constraint);
            said.Add((constraint, (await writing.RunAsync(new CampaignAct(1, Curator), _ => throw refused, () => new CampaignResult(CampaignOutcome.Done), Token)).Outcome));
        }

        Assert.Equal(refusals, said);
    }
}
