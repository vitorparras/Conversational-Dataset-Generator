using System.Globalization;
using System.Text.Json.Nodes;
using Core.Ingestion.Contracts.Residue;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Verification;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.ServerGuarantees;

/// <summary>The copy carries the request to export, still sealed and with the result of its check, the decision on it, the productions of it, what was released in them and its delivery, and the load of the restore puts them back as the copy has them, each after what it is of.</summary>
[Trait("Category", "Database")]
public sealed class RestoredExportRequestTests
{
    internal static readonly string Selection = new('a', 64);

    [DatabaseFact]
    public async Task CopyAndRestoreCarryTheRequestTheDecisionAndTheProductions()
    {
        await using var copied = await CopiedWorld.CreateAsync(seed: AskedAsync);

        await using var restored = await RestoredCopy.LoadAsync(copied);

        const string Rows = "SELECT string_agg(to_jsonb(t)::text, E'\\n' ORDER BY id) FROM content.export_request t";
        const string Decisions = "SELECT string_agg(to_jsonb(t)::text, E'\\n' ORDER BY id) FROM content.export_decision t";
        const string Runs = "SELECT string_agg(to_jsonb(t)::text, E'\\n' ORDER BY id) FROM content.export_run t";
        const string Findings = "SELECT string_agg(to_jsonb(t)::text, E'\\n' ORDER BY id) FROM content.export_finding t";
        const string Deliveries = "SELECT string_agg(to_jsonb(t)::text, E'\\n' ORDER BY id) FROM content.export_delivery t";
        var source = Assert.IsType<string>(await FidelityWorld.InSystemScopeAsync(copied.World.DataSource, 1, Rows));
        var written = Assert.Single(await File.ReadAllLinesAsync(Path.Combine(copied.Folder, "content.export_request.jsonl"), TestContext.Current.CancellationToken));
        Assert.DoesNotContain("zqx-quem-recebe", written, StringComparison.Ordinal);
        Assert.Contains("\"check_findings\": \":document\"", source, StringComparison.Ordinal);
        Assert.Equal(source, (string?)await FidelityWorld.InSystemScopeAsync(restored.App, 1, Rows));
        Assert.Equal(
            Assert.IsType<string>(await FidelityWorld.InSystemScopeAsync(copied.World.DataSource, 1, Decisions)), (string?)await FidelityWorld.InSystemScopeAsync(restored.App, 1, Decisions));
        var runs = Assert.IsType<string>(await FidelityWorld.InSystemScopeAsync(copied.World.DataSource, 1, Runs));
        Assert.Equal(["ready", "blocked", "queued"], runs.Split('\n').Select(line => JsonNode.Parse(line)!["state"]!.GetValue<string>()));
        Assert.Equal(runs, (string?)await FidelityWorld.InSystemScopeAsync(restored.App, 1, Runs));
        var findings = Assert.IsType<string>(await FidelityWorld.InSystemScopeAsync(copied.World.DataSource, 1, Findings));
        Assert.Equal(["amount", null], findings.Split('\n').Select(line => JsonNode.Parse(line)!["reason"]?.GetValue<string>()));
        Assert.Equal(findings, (string?)await FidelityWorld.InSystemScopeAsync(restored.App, 1, Findings));
        var delivery = Assert.IsType<string>(await FidelityWorld.InSystemScopeAsync(copied.World.DataSource, 1, Deliveries));
        Assert.Equal("BCDFGHJKLMNP", JsonNode.Parse(Assert.Single(delivery.Split('\n')))!["mark"]!.GetValue<string>());
        Assert.Equal(delivery, (string?)await FidelityWorld.InSystemScopeAsync(restored.App, 1, Deliveries));
    }

    // Asked for by the first person and approved by another who curates, produced once under a seal sent out, delivered, sent again, stopped by two findings, one of them released, and sent again.
    internal static async Task AskedAsync(FidelityWorld world)
    {
        var (request, second) = await ApprovedAsync(world);
        await ProduceAsync(world, request, Selection);
        await ReleaseAsync(world, request, second);
    }

    /// <summary>Asks for the set of a closed campaign in the name of the first person and approves it in the name of another who curates; answers the request and who approved.</summary>
    internal static async Task<(long Request, long Second)> ApprovedAsync(FidelityWorld world)
    {
        await world.RunAsOwnerAsync("INSERT INTO public.person (name, function_name) VALUES ('zqx-curator-2', 'Curadoria do acervo')");
        await world.MakeCuratorAsync();
        await SeededAnnotations.VersionAsync(world.DataSource, 1);
        await SeededCampaigns.CoverAsync(world.DataSource.ConnectionString, 1);
        await SeededCampaigns.CloseAsync(world.DataSource.ConnectionString, 1);
        var campaign = Assert.IsType<long>(await FidelityWorld.InSystemScopeAsync(world.DataSource, 1, "SELECT id FROM content.campaign"));
        var request = await RequestAsync(world, campaign, []);
        var second = long.Parse(Assert.Single(await world.OwnerColumnAsync("SELECT id::text FROM public.person WHERE name = 'zqx-curator-2'")), CultureInfo.InvariantCulture);
        Assert.Equal(CampaignOutcome.Done, (await world.ExportDecisions.ApproveAsync(new CampaignAct(1, second), request, Selection, TestContext.Current.CancellationToken)).Outcome);
        return (request, second);
    }

    /// <summary>Asks for the set of the campaign in the name of the first person, with the items left out by reason, and checks it; answers the request.</summary>
    internal static async Task<long> RequestAsync(FidelityWorld world, long campaign, Dictionary<string, int> leftOut, int domain = 1)
    {
        var draft = new ExportRequestDraft
        {
            Campaign = campaign,
            Condition = "zqx_restrito",
            LeavesOut = false,
            Digest = Selection,
            Recipient = "zqx-quem-recebe",
            Contract = "zqx-referencia",
            Counts = new ExportRequestCounts { Items = 1, LeftOut = leftOut, Categories = leftOut, Floors = new Dictionary<string, decimal>() },
        };
        Assert.Equal(CampaignOutcome.Done, (await world.ExportRequests.AskAsync(new CampaignAct(domain, 1), draft, TestContext.Current.CancellationToken)).Outcome);
        var request = Assert.IsType<long>(await FidelityWorld.InSystemScopeAsync(world.DataSource, domain, "SELECT max(id) FROM content.export_request"));
        var check = new ExportCheck(ExportCheckOutcome.Blocked) { Findings = [new ExportFinding(null, ResidueKind.Document)] };
        await ExportChecks.CloseAsync(world.DataSource, domain, request, check, TestContext.Current.CancellationToken);
        return request;
    }

    private static async Task ProduceAsync(FidelityWorld world, long request, string selection)
    {
        var token = TestContext.Current.CancellationToken;
        var sealer = new ChainSealer(world.DataSource, TimeProvider.System);
        _ = await sealer.RecordAsync(await sealer.MakeAsync(token), CustodyAuthor.System, token);
        var asked = await world.ExportRuns.AskAsync(new CampaignAct(1, 1), request, token);
        var produced = await world.ExportRuns.ProduceAsync(
            1, asked.Run!.Value, new ExportRunDigests(_ => selection, new string('b', 64)), new ExportRunVersions("0.1.0", new string('c', 64)), token);
        Assert.Equal(ExportRunOutcome.Ready, produced.Outcome);
        var deliveries = new ExportDeliveries(world.DataSource, new CustodyVerifier(world.DataSource, TimeProvider.System), TimeProvider.System);
        var delivery = new ExportDelivery(_ => new ExportDeliverySet(selection, "zqx_restrito"), "BCDFGHJKLMNP", new string('b', 64), new string('d', 64));
        Assert.Equal(CampaignOutcome.Done, (await deliveries.DeliverAsync(new CampaignAct(1, 1), request, delivery, token)).Outcome);
        Assert.Equal(ExportRunAskOutcome.Asked, (await world.ExportRuns.AskAsync(new CampaignAct(1, 1), request, token)).Outcome);
    }

    // The production still open is stopped by two findings, and another is sent after who approved released the first.
    private static async Task ReleaseAsync(FidelityWorld world, long request, long approver)
    {
        var token = TestContext.Current.CancellationToken;
        var run = Assert.IsType<long>(await FidelityWorld.InSystemScopeAsync(world.DataSource, 1, "SELECT max(id) FROM content.export_run"));
        var first = new FoundStretch("campanha.json", 1, 2, 4, 18, ResidueKind.Document);
        var stopped = await world.ExportRuns.BlockByResidueAsync(1, run, new string('b', 64), [first, first with { Part = 3 }], new ExportRunVersions("0.1.0", new string('c', 64)), token);
        Assert.Equal(ExportRunOutcome.Blocked, stopped.Outcome);
        var finding = Assert.IsType<long>(await FidelityWorld.InSystemScopeAsync(world.DataSource, 1, "SELECT min(id) FROM content.export_finding"));
        var released = await new ExportReleases(world.DataSource, TimeProvider.System).ReleaseAsync(new CampaignAct(1, approver), request, finding, ExportReleaseReason.Amount, token);
        Assert.Equal(CampaignOutcome.Done, released.Outcome);
        Assert.Equal(ExportRunAskOutcome.Asked, (await world.ExportRuns.AskAsync(new CampaignAct(1, 1), request, token)).Outcome);
    }
}
