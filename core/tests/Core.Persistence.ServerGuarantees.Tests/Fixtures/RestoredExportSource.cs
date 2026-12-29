using System.Diagnostics.CodeAnalysis;
using Core.Ingestion.Contracts.Residue;
using Core.Persistence.Content;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Tests.ServerGuarantees;

namespace Core.Persistence.Tests.Fixtures;

/// <summary>
/// A database whose exports went through everything they may, by the flows of the system: a request approved, produced, delivered, stopped twice by findings and sent again, with a finding released before its item
/// was emptied and one after, a request whose approval ran out, a request refused and one of another domain.
/// </summary>
[SuppressMessage("Design", "CA1515", Justification = "xunit builds the class fixture and the public test classes take it in their constructors.")]
public sealed class RestoredExportSource : IAsyncLifetime
{
    // The approval that holds for no time at all: from here on, one is born expired.
    private const string ApprovalsExpire =
        "DO $$ BEGIN EXECUTE replace(pg_get_functiondef('public.bound_export_decision'::regproc), '168 hours', '0 hours'); END $$";

    private FidelityWorld? world;

    internal FidelityWorld World => world ?? throw new InvalidOperationException("The source was not started.");

    public async ValueTask InitializeAsync()
    {
        var token = TestContext.Current.CancellationToken;
        world = await FidelityWorld.CreateAsync();
        var item = await world.Writer.AddItemTextAsync(1, ItemTexts.Of("texto bruto sintetico zqx"), token);
        await RestoredExportRequestTests.AskedAsync(world);
        var approver = await NumberAsync("SELECT max(decided_by) FROM content.export_decision");
        var code = (string)(await FidelityWorld.InSystemScopeAsync(world.DataSource, 1, "SELECT code FROM content.item_text"))!;

        var place = new FoundStretch("campanha.json", 3, 2, 4, 18, ResidueKind.Document);
        var versions = new ExportRunVersions("0.1.0", new string('c', 64));
        var stopped = await world.ExportRuns.BlockByResidueAsync(
            1, await NumberAsync("SELECT max(id) FROM content.export_run"), new string('b', 64), [place with { Code = code }, place with { Record = 4 }], versions, token);
        Assert.Equal(ExportRunOutcome.Blocked, stopped.Outcome);
        await ReleaseAsync(approver, "SELECT max(id) FROM content.export_finding WHERE item_id IS NOT NULL");
        var emptying = new ItemEmptying(ContentActor.Person(1), 1, item, EmptyingMotive.ContractRequirement, "PROT-2026/0042");
        Assert.Equal(EmptyingOutcome.Emptied, (await new ContentEmptier(world.DataSource).EmptyAsync(emptying, token)).Outcome);
        await ReleaseAsync(approver, "SELECT id FROM content.export_finding WHERE record = 4");
        Assert.Equal(ExportRunAskOutcome.Asked, (await world.ExportRuns.AskAsync(new CampaignAct(1, 1), 1, token)).Outcome);

        var campaign = await NumberAsync("SELECT max(id) FROM content.campaign");
        await world.RunAsSuperuserAsync(ApprovalsExpire);
        var expired = await RestoredExportRequestTests.RequestAsync(world, campaign, new() { ["zqx_a"] = 2, ["zqx_b"] = 11 });
        Assert.Equal(CampaignOutcome.Done, (await world.ExportDecisions.ApproveAsync(new CampaignAct(1, approver), expired, RestoredExportRequestTests.Selection, token)).Outcome);
        var refused = await RestoredExportRequestTests.RequestAsync(world, campaign, []);
        Assert.Equal(CampaignOutcome.Done, (await world.ExportDecisions.RefuseAsync(new CampaignAct(1, approver), refused, ExportRefusalReason.WrongSet, token)).Outcome);

        await SeededAnnotations.VersionAsync(world.DataSource, 2);
        await SeededCampaigns.CoverAsync(world.DataSource.ConnectionString, 2);
        await SeededCampaigns.CloseAsync(world.DataSource.ConnectionString, 2);
        var another = Assert.IsType<long>(await FidelityWorld.InSystemScopeAsync(world.DataSource, 2, "SELECT id FROM content.campaign"));
        _ = await RestoredExportRequestTests.RequestAsync(world, another, [], domain: 2);
    }

    public async ValueTask DisposeAsync()
    {
        if (world is not null)
        {
            await world.DisposeAsync();
        }
    }

    private async Task<long> NumberAsync(string statement) => Assert.IsType<long>(await FidelityWorld.InSystemScopeAsync(World.DataSource, 1, statement));

    private async Task ReleaseAsync(long approver, string finding)
    {
        var releases = new ExportReleases(World.DataSource, TimeProvider.System);
        var released = await releases.ReleaseAsync(new CampaignAct(1, approver), 1, await NumberAsync(finding), ExportReleaseReason.Amount, TestContext.Current.CancellationToken);
        Assert.Equal(CampaignOutcome.Done, released.Outcome);
    }
}
