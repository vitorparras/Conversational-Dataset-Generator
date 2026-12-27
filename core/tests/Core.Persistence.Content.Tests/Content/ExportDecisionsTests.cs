using System.Globalization;
using Core.Persistence.Content;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Content.Reading;
using Core.Persistence.Custody;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Reversal;
using static Core.Persistence.Tests.Content.SeededExportRequests;

namespace Core.Persistence.Tests.Content;

/// <summary>Another person who curates the domain approves the request or refuses it, once; the approval holds for seven days and only for the set it was given to.</summary>
[Trait("Category", "Database")]
public sealed class ExportDecisionsTests
{
    private const string Another = "abcdef0123456789abcdef0123456789abcdef0123456789abcdef0123456789";
    private const string Kept = "SELECT (SELECT count(*) FROM content.export_decision) || '|' || (SELECT count(*) FROM public.custody_event WHERE step IN ('export_approved', 'export_refused'))";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task ChangedSelectionLosesTheApproval()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (request, act) = await AskedAsync(world);

        var changed = await world.ExportDecisions.ApproveAsync(act, request, Another, Token);
        var before = await KeptAsync(world);
        var approved = await world.ExportDecisions.ApproveAsync(act, request, Digest, Token);

        Assert.Equal((CampaignOutcome.Changed, "0|0", CampaignOutcome.Done), (changed.Outcome, before, approved.Outcome));
        Assert.False((await ReadAsync(world, request)).HoldsFor(Another));
    }

    [DatabaseFact]
    public async Task RequestTheCheckDoesNotAllowIsOnlyRefused()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (waiting, act) = await AskedAsync(world, null);
        var (changed, unread, blocked) = (await AgainAsync(world, ExportCheckOutcome.Changed), await AgainAsync(world, ExportCheckOutcome.Unread), await AgainAsync(world, ExportCheckOutcome.Blocked));

        foreach (var (request, check) in new (long, ExportCheckOutcome?)[] { (waiting, null), (changed, ExportCheckOutcome.Changed), (unread, ExportCheckOutcome.Unread) })
        {
            var approved = await world.ExportDecisions.ApproveAsync(act, request, Digest, Token);
            var before = await ReadAsync(world, request);
            var refused = await world.ExportDecisions.RefuseAsync(act, request, ExportRefusalReason.Other, Token);

            Assert.Equal((CampaignOutcome.CheckForbids, check, ExportRequestStanding.Waiting, CampaignOutcome.Done), (approved.Outcome, before.Check, before.Standing, refused.Outcome));
        }

        Assert.Equal(CampaignOutcome.Done, (await world.ExportDecisions.ApproveAsync(act, blocked, Digest, Token)).Outcome);
        Assert.Equal("4|4", await KeptAsync(world));
    }

    [DatabaseFact]
    public async Task ExpiredApprovalDoesNotHold()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (request, act) = await AskedAsync(world);
        _ = await world.ExportDecisions.ApproveAsync(act, request, Digest, Token);
        _ = await world.AsSuperuserInDomainAsync(
            1,
            "ALTER TABLE content.export_decision DISABLE TRIGGER USER; UPDATE content.export_decision SET valid_until = clock_timestamp()");

        var read = await ReadAsync(world, request);
        var again = await world.ExportDecisions.ApproveAsync(act, request, Digest, Token);

        Assert.Equal((ExportRequestStanding.Expired, false, CampaignOutcome.AlreadyDecided, "1|1"), (read.Standing, read.HoldsFor(Digest), again.Outcome, await KeptAsync(world)));
    }

    [DatabaseFact]
    public async Task RefusedRequestNeverHoldsAgain()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (request, act) = await AskedAsync(world);
        (ExportRefusalReason Reason, string Name)[] cases =
            [(ExportRefusalReason.WrongSet, "wrong_set"), (ExportRefusalReason.WrongRecipient, "wrong_recipient"), (ExportRefusalReason.WrongCondition, "wrong_condition"), (ExportRefusalReason.Other, "other")];

        foreach (var (reason, name) in cases)
        {
            var refused = await world.ExportDecisions.RefuseAsync(act, request, reason, Token);
            var approved = await world.ExportDecisions.ApproveAsync(act, request, Digest, Token);

            var read = await ReadAsync(world, request);
            Assert.Equal((CampaignOutcome.Done, CampaignOutcome.AlreadyDecided), (refused.Outcome, approved.Outcome));
            Assert.Equal((ExportRequestStanding.Refused, reason, null, false), (read.Standing, read.Reason, read.ValidUntil, read.HoldsFor(Digest)));
            Assert.EndsWith($";pediu=3;motivo={name}", await ReferenceAsync(world), StringComparison.Ordinal);
            request = await AgainAsync(world, ExportCheckOutcome.Clear);
        }
    }

    [DatabaseFact]
    public async Task WhoAskedDoesNotDecideAndLeavesNoEvent()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await AskAsync(world);
        await CheckAsync(world, request);
        var own = new CampaignAct(1, Curator);

        var approved = await world.ExportDecisions.ApproveAsync(own, request, Digest, Token);
        var refused = await world.ExportDecisions.RefuseAsync(own, request, ExportRefusalReason.Other, Token);

        Assert.Equal((CampaignOutcome.OwnRequest, CampaignOutcome.OwnRequest, "0|0"), (approved.Outcome, refused.Outcome, await KeptAsync(world)));
    }

    [DatabaseFact]
    public async Task FunctionTakenBetweenTheOpeningAndTheApprovalIsRefused()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (request, act) = await AskedAsync(world);
        var opened = await world.ExportRequestReader.PartiesAsync(act, request, Token);
        await SeededGrants.RevokeAsync(world.Database, act.PersonId, "zqx-domain-a");

        var approved = await world.ExportDecisions.ApproveAsync(act, request, Digest, Token);

        Assert.Equal((ContentReadOutcome.Read, CampaignOutcome.NotCuration, "0|0"), (opened.Outcome, approved.Outcome, await KeptAsync(world)));
    }

    // The withdrawal and the decision both go to the tip of the chain, so the one that commits second starts again and sees the first.
    [DatabaseFact]
    public async Task FunctionTakenByAnotherConnectionWhileTheDecisionIsWrittenIsRefused()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (request, act) = await AskedAsync(world);
        var withdrawal = string.Create(CultureInfo.InvariantCulture, $"""
            WITH gone AS (UPDATE public.domain_grant SET revoked_at = now() WHERE person_id = {act.PersonId} AND domain_id = 1 AND revoked_at IS NULL RETURNING id)
            INSERT INTO public.custody_event (actor_system, item_kind, item_id, step, reason) SELECT true, 'domain_grant', id, 'domain_grant_revoked', 'administrative_act' FROM gone
            """);

        var approved = await Contention.WhileHeldAsync(world, () => world.ExportDecisions.ApproveAsync(act, request, Digest, Token), withdrawal, "SELECT 1");

        Assert.Equal((CampaignOutcome.NotCuration, "0|0"), (approved.Outcome, await KeptAsync(world)));
    }

    [DatabaseFact]
    public async Task TwoWhoApproveAtTheSameTimeLeaveOneDecision()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (request, act) = await AskedAsync(world);
        var third = new CampaignAct(1, await ReversalAsks.SecondCuratorAsync(world, "zqx-curator-3"));

        var both = await Task.WhenAll(world.ExportDecisions.ApproveAsync(act, request, Digest, Token), world.ExportDecisions.ApproveAsync(third, request, Digest, Token));

        Assert.Equal([CampaignOutcome.Done, CampaignOutcome.AlreadyDecided], both.Select(one => one.Outcome).OrderBy(outcome => outcome != CampaignOutcome.Done));
        Assert.Equal("1|1", await KeptAsync(world));
    }

    [DatabaseFact]
    public async Task RequestOfAnotherDomainAnswersAsOneThatDoesNotExist()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (request, act) = await AskedAsync(world);

        var ofAnother = await world.ExportDecisions.ApproveAsync(act with { DomainId = 2 }, request, Digest, Token);
        var ofNone = await world.ExportDecisions.RefuseAsync(act, request + 1000, ExportRefusalReason.Other, Token);

        Assert.Equal((CampaignOutcome.RequestUnknown, CampaignOutcome.RequestUnknown, "0|0"), (ofAnother.Outcome, ofNone.Outcome, await KeptAsync(world)));
    }

    [DatabaseFact]
    public async Task DecisionWhoseEventIsRefusedAtTheCommitIsNotKept()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (request, act) = await AskedAsync(world);
        await ReversalReveals.RefuseAtTheCommitAsync(world, "export_approved", "40001");

        var approved = await world.ExportDecisions.ApproveAsync(act, request, Digest, Token);

        Assert.Equal((CampaignOutcome.NotRecorded, CustodyOutcome.Conflict, "0|0"), (approved.Outcome, approved.Refusal?.Outcome, await KeptAsync(world)));
    }

    // The other decision arrives after this one read the request as waiting, so only the table tells.
    [DatabaseFact]
    public async Task DecisionTheTableRefusesAsTheSecondIsSaidAlreadyDecided()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (request, act) = await AskedAsync(world);
        await world.Database.ExecuteAsSuperuserAsync(
            "CREATE FUNCTION public.zqx_second() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $f$ "
            + "BEGIN RAISE EXCEPTION 'zqx' USING ERRCODE = '23505', CONSTRAINT = 'export_decision_once'; END $f$; "
            + "CREATE TRIGGER zqx_second BEFORE INSERT ON content.export_decision FOR EACH ROW EXECUTE FUNCTION public.zqx_second()");

        var approved = await world.ExportDecisions.ApproveAsync(act, request, Digest, Token);

        Assert.Equal((CampaignOutcome.AlreadyDecided, "0|0"), (approved.Outcome, await KeptAsync(world)));
    }

    [DatabaseFact]
    public async Task ApprovalHoldsForTheSetAskedForAndTheChainSaysItAndNeverWhoReceives()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (request, act) = await AskedAsync(world);

        var approved = await world.ExportDecisions.ApproveAsync(act, request, Digest, Token);

        var read = await ReadAsync(world, request);
        Assert.Equal((CampaignOutcome.Done, ExportRequestStanding.Approved, null, "1|1"), (approved.Outcome, read.Standing, read.Reason, await KeptAsync(world)));
        Assert.True(read.HoldsFor(Digest));
        Assert.Equal(await world.AsSuperuserInDomainAsync(1, "SELECT valid_until FROM content.export_decision"), read.ValidUntil?.UtcDateTime);
        var campaign = (long)(await world.AsSuperuserInDomainAsync(1, "SELECT max(id) FROM content.campaign"))!;
        var until = (string)(await world.AsSuperuserInDomainAsync(1, "SELECT to_char(valid_until AT TIME ZONE 'UTC', 'YYYYMMDD\"T\"HH24MISS\"Z\"') FROM content.export_decision"))!;

        Assert.Equal($"campanha={campaign};itens=12;fora=5;conjunto={Digest};pediu=3;ate={until}", await ReferenceAsync(world));
        Assert.Equal(act.PersonId, await world.ScalarAsync("SELECT actor_person_id FROM public.custody_event WHERE step = 'export_approved'"));
        Assert.Equal(0L, await world.ScalarAsync("SELECT count(*) FROM public.custody_event e WHERE to_jsonb(e)::text LIKE '%zqx-destino%' OR to_jsonb(e)::text LIKE '%zqx-contrato%'"));
    }

    private static async Task<(long Request, CampaignAct Act)> AskedAsync(ContentWorld world, ExportCheckOutcome? check = ExportCheckOutcome.Clear)
    {
        var request = await AskAsync(world);
        if (check is { } ended)
        {
            await CheckAsync(world, request, ended);
        }

        return (request, new CampaignAct(1, await ReversalAsks.SecondCuratorAsync(world)));
    }

    // Another request of the same campaign, with its check ended.
    private static async Task<long> AgainAsync(ContentWorld world, ExportCheckOutcome check)
    {
        var request = await AskOfAsync(world, (long)(await world.AsSuperuserInDomainAsync(1, "SELECT max(id) FROM content.campaign"))!);
        await CheckAsync(world, request, check);
        return request;
    }

    private static async Task<AskedExport> ReadAsync(ContentWorld world, long request) =>
        Assert.IsType<AskedExport>(await ExportListing.RequestAsync(world.DataSource, ContentActor.Of(SystemWork.GuaranteeCheck), 1, request, Token));

    private static async Task<string> KeptAsync(ContentWorld world) => (string)(await world.AsSuperuserInDomainAsync(1, Kept))!;

    private static async Task<string> ReferenceAsync(ContentWorld world) =>
        (string)(await world.ScalarAsync("SELECT reference FROM public.custody_event WHERE step IN ('export_approved', 'export_refused') ORDER BY sequence DESC LIMIT 1"))!;
}
