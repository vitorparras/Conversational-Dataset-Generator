using System.Text.Json.Nodes;
using Core.Persistence.Content;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Migrations;
using Core.Persistence.ServerGuarantees;
using Core.Persistence.ServerGuarantees.Restore;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.ServerGuarantees;

/// <summary>The load of a restore confers each request to export, decision on it, production of it and release in it, and its delivery, with the event the chain has of it, and names the table that does not confer, never a value.</summary>
[Trait("Category", "Database")]
public sealed class RestoredExportConferTests(RestoredExportSource source) : IClassFixture<RestoredExportSource>
{
    private const string Request = "content.export_request";
    private const string Decision = "content.export_decision";
    private const string Run = "content.export_run";
    private const string Finding = "content.export_finding";
    private const string Delivery = "content.export_delivery";
    private const string Window = "SELECT string_agg(state || ':' || coalesce(approved::text, '-'), ',' ORDER BY state) FROM public.restore_window";

    [DatabaseTheory]
    [InlineData(Request, 0, """{"requested_by":2}""")]
    [InlineData(Request, 0, """{"selection_digest":"dddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddd"}""")]
    [InlineData(Request, 0, """{"counts":"{\"items\":2,\"leftOut\":{}}"}""")]
    [InlineData(Request, 1, """{"counts":"{\"items\":1,\"leftOut\":{\"zqx_a\":2,\"zqx_b\":12}}"}""")]
    [InlineData(Request, 0, """{"counts":"{}"}""")]
    [InlineData(Decision, 0, """{"decided_by":2}""")]
    [InlineData(Decision, 0, """{"valid_until":"2099-01-01T00:00:00+00:00"}""")]
    [InlineData(Decision, 0, """{"outcome":"refused","reason":"other","valid_until":null}""")]
    [InlineData(Decision, 2, """{"reason":"other"}""")]
    [InlineData(Decision, 2, """{"outcome":"approved","reason":null,"valid_until":"2099-01-01T00:00:00+00:00"}""")]
    [InlineData(Run, 0, """{"asked_by":2}""")]
    [InlineData(Run, 3, """{"asked_by":2}""")]
    [InlineData(Run, 0, """{"content_digest":"dddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddd"}""")]
    [InlineData(Run, 0, """{"seal_sequence":1}""")]
    [InlineData(Run, 0, """{"core_version":"9.9.9"}""")]
    [InlineData(Run, 0, """{"sanitization_version":"dddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddd"}""")]
    [InlineData(Run, 1, """{"stopped_at":3}""")]
    [InlineData(Finding, 0, """{"reason":"other"}""")]
    [InlineData(Finding, 0, """{"released_by":2}""")]
    [InlineData(Finding, 0, """{"released_by":null,"released_at":null,"reason":null}""")]
    [InlineData(Finding, 1, """{"released_by":3,"released_at":"2026-12-29T12:00:00+00:00","reason":"amount"}""")]
    [InlineData(Delivery, 0, """{"delivered_by":2}""")]
    [InlineData(Delivery, 0, """{"run_id":2}""")]
    [InlineData(Delivery, 0, """{"mark":"BCDFGHJKLMNQ"}""")]
    [InlineData(Delivery, 0, """{"condition":"zqx_outro"}""")]
    [InlineData(Delivery, 0, """{"content_digest":"eeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeee"}""")]
    [InlineData(Delivery, 0, """{"archive_digest":"eeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeee"}""")]
    public async Task RowThatIsNotAsItsEventTellsIsRefusedNamingTheTable(string table, int row, string change)
    {
        var refused = await LoadedAsync(copy => copy.Rewrite(table, rows =>
        {
            foreach (var (column, value) in JsonNode.Parse(change)!.AsObject())
            {
                rows[row][column] = value?.DeepClone();
            }

            return rows;
        }));

        AssertRefused(table, refused);
    }

    [DatabaseTheory]
    [InlineData(Decision, 0)]
    [InlineData(Decision, 2)]
    [InlineData(Run, 0)]
    [InlineData(Run, 1)]
    [InlineData(Finding, 2)]
    [InlineData(Delivery, 0)]
    public async Task EventWithoutItsRowIsRefusedNamingTheTable(string table, int row)
    {
        var refused = await LoadedAsync(copy =>
        {
            copy.Rewrite(table, rows => rows.Where((_, at) => at != row));
            if (table == Run && row == 0)
            {
                // The delivery is of the first production, and the database would refuse it before the rows are conferred.
                copy.Rewrite(Delivery, _ => []);
            }
        });

        AssertRefused(table, refused);
    }

    [DatabaseFact]
    public async Task EventOfTheRequestWithoutItsRowIsRefusedNamingTheTable()
    {
        var refused = await LoadedAsync(copy =>
        {
            copy.Rewrite(Request, rows => rows.Take(2));
            copy.Rewrite(Decision, rows => rows.Take(2));
        });

        AssertRefused(Request, refused);
    }

    [DatabaseFact]
    public async Task ReleaseWithoutItsRowIsRefusedWhenTheItemEmptiedIsOfAnotherCampaign()
    {
        await using var world = await FidelityWorld.CreateAsync();
        var token = TestContext.Current.CancellationToken;
        await RestoredExportRequestTests.AskedAsync(world);
        var item = await world.Writer.AddItemTextAsync(1, ItemTexts.Of("texto bruto sintetico zqx"), token);
        await SeededCampaigns.CoverAsync(world.DataSource.ConnectionString, 1);
        await SeededCampaigns.CloseAsync(world.DataSource.ConnectionString, 1);
        var emptying = new ItemEmptying(ContentActor.Person(1), 1, item, EmptyingMotive.ContractRequirement, "PROT-2026/0042");
        Assert.Equal(EmptyingOutcome.Emptied, (await new ContentEmptier(world.DataSource).EmptyAsync(emptying, token)).Outcome);
        const string Campaigns = "SELECT count(*) || '|' || count(*) FILTER (WHERE campaign_id IN (SELECT campaign_id FROM content.export_request)) FROM content.campaign_item";
        Assert.Equal("1|0", await FidelityWorld.InSystemScopeAsync(world.DataSource, 1, Campaigns));

        var refused = await LoadedAsync(world, copy => copy.Rewrite(Finding, rows => rows.Skip(1)));

        AssertRefused(Finding, refused);
    }

    [DatabaseFact]
    public async Task WholeCopyWithAnItemEmptiedAndAnApprovalThatRanOutComesBack()
    {
        Assert.Equal(1L, await FidelityWorld.InSystemScopeAsync(source.World.DataSource, 1, "SELECT count(*) FROM content.export_delivery"));
        Assert.Equal(3L, await FidelityWorld.InSystemScopeAsync(source.World.DataSource, 1, "SELECT count(*) FROM content.export_finding"));
        Assert.Equal(1L, await FidelityWorld.InSystemScopeAsync(source.World.DataSource, 1, "SELECT count(*) FROM content.export_decision WHERE valid_until <= clock_timestamp()"));

        var (result, window) = await LoadedAsync(_ => { });

        Assert.Equal((RestoreOutcome.Restored, string.Empty, "closed:true,opened:-|1"), (result.Outcome, result.Detail, window));
    }

    [DatabaseFact]
    public async Task ExportsOfBeforeTheFindingsAndTheTamperingComeBackFromTheMigratedDatabase()
    {
        await using var world = await FidelityWorld.CreateAsync(before: "202612281500-export-finding");
        var token = TestContext.Current.CancellationToken;
        var (request, _) = await RestoredExportRequestTests.ApprovedAsync(world);
        var asked = await world.ExportRuns.AskAsync(new CampaignAct(1, 1), request, token);
        var stopped = await world.ExportRuns.BlockAsync(1, asked.Run!.Value, ExportRunCheck.Seal, new ExportRunVersions("0.1.0", new string('c', 64)), token);
        var waiting = await world.ExportRuns.AskAsync(new CampaignAct(1, 1), request, token);
        _ = await world.MigrateAsync(EmbeddedMigrations.Load());

        var (result, window) = await LoadedAsync(world, _ => { });

        Assert.Equal((ExportRunOutcome.Blocked, ExportRunAskOutcome.Asked), (stopped.Outcome, waiting.Outcome));
        Assert.Equal((RestoreOutcome.Restored, string.Empty, "closed:true,opened:-|1"), (result.Outcome, result.Detail, window));
    }

    // The whole detail is compared, so nothing of the row is in it.
    internal static void AssertRefused(string table, (RestoreResult Result, string Window) refused)
    {
        Assert.Equal((RestoreOutcome.RowsRefused, $"a tabela {table} não confere com os eventos da cadeia"), (refused.Result.Outcome, refused.Result.Detail));
        Assert.Equal("closed:false,opened:-|0", refused.Window);
    }

    private Task<(RestoreResult Result, string Window)> LoadedAsync(Action<CopyFolder> change) => LoadedAsync(source.World, change);

    // Loads the copy of the database, changed, into a new one, and answers with the window and how many restores the chain records.
    internal static async Task<(RestoreResult Result, string Window)> LoadedAsync(FidelityWorld world, Action<CopyFolder> change)
    {
        using var copy = await CopyFolder.OfAsync(world);
        var (sequence, digest) = await CopyFolder.TipOfAsync(world);
        change(copy);
        await using var destination = await FidelityWorld.CreateAsync(seeded: false);

        var result = await new RestoreLoader(destination.DataSource, new GuaranteeVerifier(destination.DataSource), TimeProvider.System)
            .LoadAsync(RestoreCopy.Open(copy.Path), new RestoreTip(sequence, digest), TestContext.Current.CancellationToken);

        var window = Assert.Single(await destination.OwnerColumnAsync(Window));
        return (result, window + "|" + Assert.Single(await destination.OwnerColumnAsync("SELECT count(*)::text FROM public.custody_event WHERE step = 'restored'")));
    }
}
