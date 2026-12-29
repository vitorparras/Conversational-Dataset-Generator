using System.Globalization;
using Core.Persistence.Content;
using Core.Persistence.Content.Reporting;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.ServerGuarantees;

/// <summary>The copy carries the reports of personal data, and the load of the restore puts them back as the copy has them, the decided one still decided by who decided it.</summary>
[Trait("Category", "Database")]
public sealed class RestoredReportsTests
{
    private const string Rows =
        "SELECT pg_catalog.string_agg(pg_catalog.concat_ws(':', id, item_id, span_start, span_end, clearance, motive, reported_by, reported_at, state, decided_by, decided_at), ',' ORDER BY id) "
        + "FROM content.personal_data_report";

    [DatabaseFact]
    public async Task CopyAndRestoreCarryTheReportsWithTheirDecisions()
    {
        await using var copied = await CopiedWorld.CreateAsync(seed: ReportedAsync);

        await using var restored = await RestoredCopy.LoadAsync(copied);

        var source = (string?)await FidelityWorld.InSystemScopeAsync(copied.World.DataSource, 1, Rows);
        var lines = await File.ReadAllLinesAsync(Path.Combine(copied.Folder, "content.personal_data_report.jsonl"), TestContext.Current.CancellationToken);
        Assert.Equal(2, lines.Length);
        Assert.Contains($":rejected:{await CuratorAsync(copied.World)}:", source, StringComparison.Ordinal);
        Assert.Equal(source, (string?)await FidelityWorld.InSystemScopeAsync(restored.App, 1, Rows));
    }

    // Two reports of who annotates, the first rejected by who curates, and the grants of both end before the copy.
    private static async Task ReportedAsync(FidelityWorld world)
    {
        var token = TestContext.Current.CancellationToken;
        await world.RunAsOwnerAsync(["INSERT INTO public.person (name, function_name) VALUES ('zqx-curator', '" + PersonFunctions.Curation + "')", .. SeededGrants.FollowingTheRegistry]);
        var curator = await CuratorAsync(world);
        var item = await world.Writer.AddPseudonymizedItemAsync(1, ItemTexts.PseudonymizedItem("texto bruto zqx", "texto sanitizado zqx", "texto pseudonimizado zqx"), token);
        await world.AssignAsync(1);
        var clearance = Assert.NotNull(await new Annotations(world.DataSource, TimeProvider.System, SeededAnnotations.Alike).ClearanceOfAsync(1, 1, item, token));
        var reports = new PersonalDataReports(world.DataSource, TimeProvider.System);
        AnnotationSupport span = new(item, 1, 0, 5, clearance);
        Assert.Equal(ReportOutcome.Recorded, await reports.RecordAsync(new(1, 1, [span, span with { Start = 6, End = 10 }], ReportMotive.Context), token));

        Assert.Equal(ReportDecisionOutcome.Decided, await reports.RejectAsync(curator, 1, 1, token));
        await world.RunAsOwnerAsync("UPDATE public.domain_grant SET revoked_at = now() WHERE revoked_at IS NULL");
    }

    private static async Task<long> CuratorAsync(FidelityWorld world) =>
        long.Parse(Assert.Single(await world.OwnerColumnAsync("SELECT id::text FROM public.person WHERE name = 'zqx-curator'")), CultureInfo.InvariantCulture);
}
