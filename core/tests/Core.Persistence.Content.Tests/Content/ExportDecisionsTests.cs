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
    public async Task ApprovalHoldsForTheSetThatWasAskedFor()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (request, act) = await AskedAsync(world);

        var approved = await world.ExportDecisions.ApproveAsync(act, request, Digest, Token);

        var read = await ReadAsync(world, request);
        Assert.Equal((CampaignOutcome.Done, ExportRequestStanding.Approved, null, "1|1"), (approved.Outcome, read.Standing, read.Reason, await KeptAsync(world)));
        Assert.True(read.HoldsFor(Digest));
        Assert.NotNull(read.ValidUntil);
    }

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

    [DatabaseTheory]
    [InlineData(null)]
    [InlineData(ExportCheckOutcome.Changed)]
    [InlineData(ExportCheckOutcome.Unread)]
    public async Task RequestTheCheckDoesNotAllowIsOnlyRefused(ExportCheckOutcome? check)
    {
        await using var world = await ContentWorld.CreateAsync();
        var (request, act) = await AskedAsync(world, check);

        var approved = await world.ExportDecisions.ApproveAsync(act, request, Digest, Token);
        var before = await KeptAsync(world);
        var refused = await world.ExportDecisions.RefuseAsync(act, request, ExportRefusalReason.Other, Token);

        Assert.Equal((CampaignOutcome.CheckForbids, "0|0", CampaignOutcome.Done), (approved.Outcome, before, refused.Outcome));
        Assert.Equal((check, ExportRequestStanding.Refused), ((await ReadAsync(world, request)).Check, (await ReadAsync(world, request)).Standing));
    }

    [DatabaseFact]
    public async Task WhatTheProductionWouldStopAtCanBeApproved()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (request, act) = await AskedAsync(world, ExportCheckOutcome.Blocked);

        var approved = await world.ExportDecisions.ApproveAsync(act, request, Digest, Token);

        Assert.Equal((CampaignOutcome.Done, true), (approved.Outcome, (await ReadAsync(world, request)).HoldsFor(Digest)));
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

    [DatabaseTheory]
    [InlineData(ExportRefusalReason.WrongSet, "wrong_set")]
    [InlineData(ExportRefusalReason.WrongRecipient, "wrong_recipient")]
    [InlineData(ExportRefusalReason.WrongCondition, "wrong_condition")]
    [InlineData(ExportRefusalReason.Other, "other")]
    public async Task RefusedRequestNeverHoldsAgain(ExportRefusalReason reason, string name)
    {
        await using var world = await ContentWorld.CreateAsync();
        var (request, act) = await AskedAsync(world);

        var refused = await world.ExportDecisions.RefuseAsync(act, request, reason, Token);
        var approved = await world.ExportDecisions.ApproveAsync(act, request, Digest, Token);

        var read = await ReadAsync(world, request);
        Assert.Equal((CampaignOutcome.Done, CampaignOutcome.AlreadyDecided, "1|1"), (refused.Outcome, approved.Outcome, await KeptAsync(world)));
        Assert.Equal((ExportRequestStanding.Refused, reason, null, false), (read.Standing, read.Reason, read.ValidUntil, read.HoldsFor(Digest)));
        Assert.EndsWith($";pediu=3;motivo={name}", await ReferenceAsync(world), StringComparison.Ordinal);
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

    [DatabaseTheory]
    [InlineData("40001", CustodyOutcome.Conflict)]
    [InlineData("CE002", CustodyOutcome.ChainBroken)]
    public async Task DecisionWhoseEventIsRefusedAtTheCommitIsNotKept(string sqlState, CustodyOutcome refusal)
    {
        await using var world = await ContentWorld.CreateAsync();
        var (request, act) = await AskedAsync(world);
        await ReversalReveals.RefuseAtTheCommitAsync(world, "export_approved", sqlState);

        var approved = await world.ExportDecisions.ApproveAsync(act, request, Digest, Token);

        Assert.Equal((CampaignOutcome.NotRecorded, refusal, "0|0"), (approved.Outcome, approved.Refusal?.Outcome, await KeptAsync(world)));
    }

    [DatabaseFact]
    public async Task ChainSaysTheTwoPeopleTheSetAndUntilWhenAndNeverWhoReceives()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (request, act) = await AskedAsync(world);
        _ = await world.ExportDecisions.ApproveAsync(act, request, Digest, Token);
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

    private static async Task<AskedExport> ReadAsync(ContentWorld world, long request) =>
        Assert.IsType<AskedExport>(await world.ExportRequestReader.ReadAsync(ContentActor.Of(SystemWork.GuaranteeCheck), 1, request, Token));

    private static async Task<string> KeptAsync(ContentWorld world) => (string)(await world.AsSuperuserInDomainAsync(1, Kept))!;

    private static async Task<string> ReferenceAsync(ContentWorld world) =>
        (string)(await world.ScalarAsync("SELECT reference FROM public.custody_event WHERE step IN ('export_approved', 'export_refused')"))!;
}
