using System.Globalization;
using Core.Ingestion.Contracts.Residue;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.ServerGuarantees;

/// <summary>The copy carries the request to export, still sealed and with the result of its check, and the decision on it, and the load of the restore puts them back as the copy has them, each after what it is of.</summary>
[Trait("Category", "Database")]
public sealed class RestoredExportRequestTests
{
    [DatabaseFact]
    public async Task CopyAndRestoreCarryTheRequestAndTheDecision()
    {
        await using var copied = await CopiedWorld.CreateAsync(seed: AskedAsync);

        await using var restored = await RestoredCopy.LoadAsync(copied);

        const string Rows = "SELECT string_agg(to_jsonb(t)::text, E'\\n' ORDER BY id) FROM content.export_request t";
        const string Decisions = "SELECT string_agg(to_jsonb(t)::text, E'\\n' ORDER BY id) FROM content.export_decision t";
        var source = Assert.IsType<string>(await FidelityWorld.InSystemScopeAsync(copied.World.DataSource, 1, Rows));
        var written = Assert.Single(await File.ReadAllLinesAsync(Path.Combine(copied.Folder, "content.export_request.jsonl"), TestContext.Current.CancellationToken));
        Assert.DoesNotContain("zqx-quem-recebe", written, StringComparison.Ordinal);
        Assert.Contains("\"check_findings\": \":document\"", source, StringComparison.Ordinal);
        Assert.Equal(source, (string?)await FidelityWorld.InSystemScopeAsync(restored.App, 1, Rows));
        Assert.Equal(
            Assert.IsType<string>(await FidelityWorld.InSystemScopeAsync(copied.World.DataSource, 1, Decisions)), (string?)await FidelityWorld.InSystemScopeAsync(restored.App, 1, Decisions));
    }

    // Asked for by the first person and approved by another who curates.
    private static async Task AskedAsync(FidelityWorld world)
    {
        await world.RunAsOwnerAsync("INSERT INTO public.person (name, function_name) VALUES ('zqx-curator-2', 'Curadoria do acervo')");
        await world.MakeCuratorAsync();
        await SeededAnnotations.VersionAsync(world.DataSource, 1);
        await SeededCampaigns.CoverAsync(world.DataSource.ConnectionString, 1);
        await SeededCampaigns.CloseAsync(world.DataSource.ConnectionString, 1);
        var campaign = Assert.IsType<long>(await FidelityWorld.InSystemScopeAsync(world.DataSource, 1, "SELECT id FROM content.campaign"));
        var draft = new ExportRequestDraft
        {
            Campaign = campaign,
            Condition = "zqx_restrito",
            LeavesOut = false,
            Digest = new string('a', 64),
            Recipient = "zqx-quem-recebe",
            Contract = "zqx-referencia",
            Counts = new ExportRequestCounts
            {
                Items = 1,
                LeftOut = new Dictionary<string, int>(),
                Categories = new Dictionary<string, int>(),
                Floors = new Dictionary<string, decimal>(),
            },
        };

        Assert.Equal(CampaignOutcome.Done, (await world.ExportRequests.AskAsync(new CampaignAct(1, 1), draft, TestContext.Current.CancellationToken)).Outcome);
        var check = new ExportCheck(ExportCheckOutcome.Blocked) { Findings = [new ExportFinding(null, ResidueKind.Document)] };
        await ExportChecks.CloseAsync(world.DataSource, 1, 1, check, TestContext.Current.CancellationToken);
        var request = Assert.IsType<long>(await FidelityWorld.InSystemScopeAsync(world.DataSource, 1, "SELECT id FROM content.export_request"));
        var second = long.Parse(Assert.Single(await world.OwnerColumnAsync("SELECT id::text FROM public.person WHERE name = 'zqx-curator-2'")), CultureInfo.InvariantCulture);
        Assert.Equal(CampaignOutcome.Done, (await world.ExportDecisions.ApproveAsync(new CampaignAct(1, second), request, draft.Digest, TestContext.Current.CancellationToken)).Outcome);
    }
}
