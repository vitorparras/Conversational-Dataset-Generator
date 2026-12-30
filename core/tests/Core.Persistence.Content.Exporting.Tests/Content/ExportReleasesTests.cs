using Core.Ingestion.Contracts.Residue;
using Core.Persistence.Content;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Custody;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Reversal;
using static Core.Persistence.Tests.Content.SeededExportRequests;
using static Core.Persistence.Tests.Content.SeededExportRuns;

namespace Core.Persistence.Tests.Content;

/// <summary>What the audit found is released by who approved the export and by nobody else, one finding at a time, for the same files of the same request, and the chain says who, when, which and why.</summary>
[Trait("Category", "Database")]
public sealed class ExportReleasesTests
{
    private const string Released = "SELECT coalesce(string_agg(id || ':' || released_by || ':' || reason, ',' ORDER BY id), 'none') FROM content.export_finding WHERE released_at IS NOT NULL";

    private const string Told = "SELECT coalesce(string_agg(actor_person_id || '|' || item_kind || '|' || item_id || '|' || reference, ',' ORDER BY sequence), 'none') FROM public.custody_event WHERE step = 'export_released'";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task OnlyTheApproverReleases()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ApprovedAsync(world);
        var approver = await world.PersonAsync("zqx-curator-2");
        var third = await ReversalAsks.SecondCuratorAsync(world, "zqx-curator-3");
        var finding = Assert.Single(await BlockedAsync(world, request, Digest, Outside));

        var asker = await ReleaseAsync(world, Curator, request, finding);
        var other = await ReleaseAsync(world, third, request, finding);
        var annotator = await ReleaseAsync(world, 1, request, finding);
        var before = (await world.AsSuperuserInDomainAsync(1, Released), await world.ScalarAsync(Told));
        var released = await ReleaseAsync(world, approver, request, finding);

        Assert.Equal((CampaignOutcome.NotApprover, CampaignOutcome.NotApprover, CampaignOutcome.NotCuration, CampaignOutcome.Done), (asker, other, annotator, released));
        Assert.Equal(("none", "none"), before);
        Assert.Equal($"{finding}:{approver}:amount", await world.AsSuperuserInDomainAsync(1, Released));
        Assert.Equal($"{approver}|export_request|{request}|achado={finding};motivo=amount", await world.ScalarAsync(Told));
    }

    [DatabaseFact]
    public async Task WhoApprovedAndNoLongerCuratesReleasesNothing()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ApprovedAsync(world);
        var approver = await world.PersonAsync("zqx-curator-2");
        var finding = Assert.Single(await BlockedAsync(world, request, Digest, Outside));
        await SeededGrants.RevokeAsync(world.Database, approver, "zqx-domain-a");

        Assert.Equal(CampaignOutcome.NotCuration, await ReleaseAsync(world, approver, request, finding));
        Assert.Equal("none", await world.AsSuperuserInDomainAsync(1, Released));
    }

    [DatabaseFact]
    public async Task ApprovalThatRanOutReleasesNothing()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ApprovedAsync(world);
        var finding = Assert.Single(await BlockedAsync(world, request, Digest, Outside));
        await ExpireAsync(world);

        Assert.Equal(CampaignOutcome.NotApprover, await ReleaseAsync(world, await world.PersonAsync("zqx-curator-2"), request, finding));
        Assert.Equal("none", await world.AsSuperuserInDomainAsync(1, Released));
    }

    [DatabaseFact]
    public async Task FindingIsReleasedOnceAndOnlyUnderItsOwnRequest()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ApprovedAsync(world);
        var approver = await world.PersonAsync("zqx-curator-2");
        var other = await AskOfAsync(world, (long)(await world.AsSuperuserInDomainAsync(1, "SELECT max(id) FROM content.campaign"))!);
        var finding = Assert.Single(await BlockedAsync(world, request, Digest, Outside));

        CampaignOutcome[] outcomes =
        [
            await ReleaseAsync(world, approver, other, finding), await ReleaseAsync(world, approver, request, finding + 1000),
            await ReleaseAsync(world, approver, request, finding), await ReleaseAsync(world, approver, request, finding)
        ];

        Assert.Equal([CampaignOutcome.FindingUnknown, CampaignOutcome.FindingUnknown, CampaignOutcome.Done, CampaignOutcome.FindingUnknown], outcomes);
        Assert.Equal($"{approver}|export_request|{request}|achado={finding};motivo=amount", await world.ScalarAsync(Told));
    }

    [DatabaseFact]
    public async Task EveryReasonIsKeptAndToldByItsName()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ApprovedAsync(world);
        var act = new CampaignAct(1, await world.PersonAsync("zqx-curator-2"));
        var reasons = Enum.GetValues<ExportReleaseReason>();
        var findings = await BlockedAsync(world, request, Digest, [.. reasons.Select((_, at) => Outside with { Part = at })]);

        foreach (var (reason, finding) in reasons.Zip(findings))
        {
            Assert.Equal(CampaignOutcome.Done, (await world.ExportReleases.ReleaseAsync(act, request, finding, reason, Token)).Outcome);
        }

        string[] names = ["protocol_number", "amount", "invented_example", "other"];
        Assert.Equal(string.Join(',', findings.Zip(names, (finding, name) => $"{finding}:{act.PersonId}:{name}")), await world.AsSuperuserInDomainAsync(1, Released));
        Assert.Equal(string.Join(',', findings.Zip(names, (finding, name) => $"{act.PersonId}|export_request|{request}|achado={finding};motivo={name}")), await world.ScalarAsync(Told));
    }

    [DatabaseFact]
    public async Task ReleaseTheChainDoesNotTakeReleasesNothing()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ApprovedAsync(world);
        var act = new CampaignAct(1, await world.PersonAsync("zqx-curator-2"));
        var finding = Assert.Single(await BlockedAsync(world, request, Digest, Outside));
        await ReversalReveals.RefuseAtTheCommitAsync(world, "export_released", "40001");

        var refused = await world.ExportReleases.ReleaseAsync(act, request, finding, ExportReleaseReason.Amount, Token);
        await world.Database.ExecuteAsSuperuserAsync("DROP TRIGGER zqx_refuses ON public.custody_event");
        await world.BreakTheChainAsync();
        var broken = await world.ExportReleases.ReleaseAsync(act, request, finding, ExportReleaseReason.Amount, Token);

        Assert.Equal((CampaignOutcome.NotRecorded, CustodyOutcome.Conflict), (refused.Outcome, refused.Refusal?.Outcome));
        Assert.Equal((CampaignOutcome.NotRecorded, CustodyOutcome.ChainBroken), (broken.Outcome, broken.Refusal?.Outcome));
        Assert.Equal(("none", "none"), (await world.AsSuperuserInDomainAsync(1, Released), await world.ScalarAsync(Told)));
    }

    [DatabaseFact]
    public async Task ReleaseStandsOnlyForTheFilesAndTheRequestItWasGivenFor()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ApprovedAsync(world);
        var approver = await world.PersonAsync("zqx-curator-2");
        var finding = Assert.Single(await BlockedAsync(world, request, Digest, Outside));
        var blocked = await world.ExportRuns.ReleasedAsync(1, request, Digest, Token);
        _ = await ReleaseAsync(world, approver, request, finding);

        var again = await BlockedAsync(world, request, Digest, Outside);
        var changed = await BlockedAsync(world, request, Digests.Content, Outside);

        Assert.Empty(blocked);
        Assert.Equal([finding], again);
        Assert.Equal(2, changed.Length);
        Assert.Equal([Outside], await world.ExportRuns.ReleasedAsync(1, request, Digest, Token));
        Assert.Empty(await world.ExportRuns.ReleasedAsync(1, request, Digests.Content, Token));
        Assert.Empty(await world.ExportRuns.ReleasedAsync(1, request + 1000, Digest, Token));
        Assert.Empty(await world.ExportRuns.ReleasedAsync(2, request, Digest, Token));
    }

    [DatabaseFact]
    public async Task TwoKindsOfTheSameStretchAreTwoFindingsAndEachIsReleasedByItself()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ApprovedAsync(world);
        var approver = await world.PersonAsync("zqx-curator-2");
        var contact = Outside with { Kind = ResidueKind.Contact };
        var findings = await BlockedAsync(world, request, Digest, Outside, contact);
        var ofTheContact = (long)(await world.AsSuperuserInDomainAsync(1, "SELECT id FROM content.export_finding WHERE kind = 'contact'"))!;

        var released = await ReleaseAsync(world, approver, request, ofTheContact);

        Assert.Equal((2, CampaignOutcome.Done), (findings.Length, released));
        Assert.Equal([contact], await world.ExportRuns.ReleasedAsync(1, request, Digest, Token));
    }

    [DatabaseFact]
    public async Task EmptyingAnItemTakesItsFindingsAndLeavesTheEventWithoutThePlace()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ApprovedAsync(world);
        var item = await world.Writer.AddPseudonymizedItemAsync(1, PseudonymizedTexts.Holding(PseudonymizedTexts.Draw(1)), Token);
        var code = (string)(await world.AsSuperuserInDomainAsync(1, "SELECT code FROM content.item_text WHERE id = @id", ("id", item)))!;
        var approver = await world.PersonAsync("zqx-curator-2");
        var inside = new FoundStretch("itens.jsonl", 1, 3, 4, 18, ResidueKind.MapName) { Code = code };
        var findings = await BlockedAsync(world, request, Digest, Outside, inside);
        var ofTheItem = (long)(await world.AsSuperuserInDomainAsync(1, "SELECT id FROM content.export_finding WHERE item_id = @item", ("item", item)))!;
        _ = await ReleaseAsync(world, approver, request, ofTheItem);

        var emptied = await world.Emptier.EmptyAsync(new ItemEmptying(ContentActor.Person(Curator), 1, item, EmptyingMotive.ContractRequirement, "PROT-2026/0042"), Token);
        var left = await BlockedAsync(world, request, Digest, inside);

        Assert.Equal(2, findings.Length);
        Assert.Equal(EmptyingOutcome.Emptied, emptied.Outcome);
        Assert.Equal(findings.Where(finding => finding != ofTheItem), left);
        Assert.Equal($"{approver}|export_request|{request}|achado={ofTheItem};motivo=amount", await world.ScalarAsync(Told));
    }

    [DatabaseFact]
    public async Task FindingsAreReadWithTheirPlaceAndOnlyTheApproverMayReleaseThem()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ApprovedAsync(world);
        var item = await world.Writer.AddPseudonymizedItemAsync(1, PseudonymizedTexts.Holding(PseudonymizedTexts.Draw(1)), Token);
        var code = (string)(await world.AsSuperuserInDomainAsync(1, "SELECT code FROM content.item_text WHERE id = @id", ("id", item)))!;
        var approver = await world.PersonAsync("zqx-curator-2");
        var third = await ReversalAsks.SecondCuratorAsync(world, "zqx-curator-3");
        var inside = new FoundStretch("itens.jsonl", 1, 3, 4, 18, ResidueKind.MapName) { Code = code };
        _ = await BlockedAsync(world, request, Digest, Outside, inside);
        var ofTheItem = (long)(await world.AsSuperuserInDomainAsync(1, "SELECT id FROM content.export_finding WHERE item_id = @item", ("item", item)))!;
        _ = await ReleaseAsync(world, approver, request, ofTheItem);

        var read = await FindingsAsync(world, approver, request);
        KeptFindings[] others = [await FindingsAsync(world, Curator, request), await FindingsAsync(world, third, request)];
        KeptFindings[] none = [await FindingsAsync(world, 1, request), await FindingsAsync(world, approver, request + 1000)];
        await ExpireAsync(world);
        var expired = await FindingsAsync(world, approver, request);

        Assert.True(read.MayRelease);
        Assert.Equal(new KeptFinding(ofTheItem, item, inside, true), Assert.Single(read.Found, found => found.Item is not null));
        Assert.Equal([(Outside, false)], read.Found.Where(found => found.Item is null).Select(found => (found.Place, found.IsReleased)));
        Assert.All([.. others, expired], seen => Assert.Equal((2, false), (seen.Found.Count, seen.MayRelease)));
        Assert.All(none, seen => Assert.Equal((0, false), (seen.Found.Count, seen.MayRelease)));
    }

    [DatabaseFact]
    public async Task OnlyTheFindingsOfTheFilesThatStoppedItLastAreRead()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ApprovedAsync(world);
        _ = await BlockedAsync(world, request, Digest, Outside);
        var later = Outside with { Part = 7 };
        _ = await BlockedAsync(world, request, Digests.Content, later);

        var read = await FindingsAsync(world, await world.PersonAsync("zqx-curator-2"), request);

        Assert.Equal([later], read.Found.Select(found => found.Place));
    }

    [DatabaseFact]
    public async Task FilesBackToWhatTheyWereAreReadOnceTheLaterOnesWereReleased()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ApprovedAsync(world);
        var approver = await world.PersonAsync("zqx-curator-2");
        var later = Outside with { Part = 7 };
        _ = await BlockedAsync(world, request, Digest, Outside);
        var released = (await BlockedAsync(world, request, Digests.Content, later))[^1];
        _ = await ReleaseAsync(world, approver, request, released);

        var before = await FindingsAsync(world, approver, request);
        var kept = await BlockedAsync(world, request, Digest, Outside);
        var back = await FindingsAsync(world, approver, request);

        Assert.Equal(2, kept.Length);
        Assert.Equal([(later, true)], before.Found.Select(found => (found.Place, found.IsReleased)));
        Assert.Equal([(Outside, false)], back.Found.Select(found => (found.Place, found.IsReleased)));
    }

    // It changes nothing of what is read, whether it still runs or another check stopped it.
    [DatabaseTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ProductionNotStoppedByTheAuditLeavesTheFindingsAsTheyWere(bool isStopped)
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ApprovedAsync(world);
        var approver = await world.PersonAsync("zqx-curator-2");
        var later = Outside with { Part = 7 };
        _ = await BlockedAsync(world, request, Digest, Outside);
        var released = (await BlockedAsync(world, request, Digests.Content, later))[^1];
        _ = await ReleaseAsync(world, approver, request, released);
        var run = await SendAsync(world, request);
        if (isStopped)
        {
            Assert.Equal(ExportRunOutcome.Blocked, (await world.ExportRuns.BlockAsync(1, run, ExportRunCheck.Seal, Versions, Token)).Outcome);
        }

        var read = await FindingsAsync(world, approver, request);

        Assert.Equal([(later, true)], read.Found.Select(found => (found.Place, found.IsReleased)));
    }

    [DatabaseFact]
    public async Task ProductionAlreadyClosedKeepsNoFinding()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ApprovedAsync(world);
        var run = await SendAsync(world, request);
        _ = await world.ExportRuns.BlockAsync(1, run, ExportRunCheck.Seal, Versions, Token);

        var late = await world.ExportRuns.BlockByResidueAsync(1, run, Digest, [Outside], Versions, Token);

        Assert.Equal(ExportRunOutcome.NotOpen, late.Outcome);
        Assert.Equal(0L, await world.AsSuperuserInDomainAsync(1, "SELECT count(*) FROM content.export_finding"));
    }

    private static Task<KeptFindings> FindingsAsync(ContentWorld world, long person, long request) => world.ExportReleases.FindingsAsync(new CampaignAct(1, person), request, Token);

    private static async Task<CampaignOutcome> ReleaseAsync(ContentWorld world, long person, long request, long finding) =>
        (await world.ExportReleases.ReleaseAsync(new CampaignAct(1, person), request, finding, ExportReleaseReason.Amount, Token)).Outcome;
}
