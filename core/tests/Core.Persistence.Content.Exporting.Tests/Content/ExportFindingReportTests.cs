using Core.Ingestion.Contracts.Residue;
using Core.Persistence.Content;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Content.Reporting;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Reversal;
using static Core.Persistence.Tests.Content.SeededExportRequests;
using static Core.Persistence.Tests.Content.SeededExportRuns;

namespace Core.Persistence.Tests.Content;

/// <summary>What the audit found in the text of an item is reported by who approved the export and by nobody else of the curation, at the very place found, while the approval holds, and someone else decides it.</summary>
[Trait("Category", "Database")]
public sealed class ExportFindingReportTests
{
    private const int Start = 4;
    private const int End = 18;

    private const string Reports = "SELECT coalesce(string_agg(concat_ws('|', item_id, span_start, span_end, reported_by, state), ',' ORDER BY id), 'none') FROM content.personal_data_report";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task OnlyTheApproverReportsAndOnlyThePlaceFound()
    {
        await using var world = await ContentWorld.CreateAsync();
        var item = await FoundAsync(world);
        var approver = await world.PersonAsync("zqx-curator-2");
        var third = await ReversalAsks.SecondCuratorAsync(world, "zqx-curator-3");

        ReportOutcome[] refused =
        [
            await ReportAsync(world, Curator, item), await ReportAsync(world, third, item), await ReportAsync(world, approver, item, Start, End - 1), await ReportAsync(world, approver, item, Start + 1)
        ];
        var before = await world.AsSuperuserInDomainAsync(1, Reports);
        var reported = await ReportAsync(world, approver, item);

        Assert.All(refused, outcome => Assert.Equal(ReportOutcome.WithoutGrant, outcome));
        Assert.Equal("none", before);
        Assert.Equal(ReportOutcome.Recorded, reported);
        Assert.Equal($"{item}|{Start}|{End}|{approver}|open", await world.AsSuperuserInDomainAsync(1, Reports));
    }

    [DatabaseFact]
    public async Task ApproverWhoReportedLeavesTheDecisionToSomeoneElse()
    {
        await using var world = await ContentWorld.CreateAsync();
        var item = await FoundAsync(world);
        var approver = await world.PersonAsync("zqx-curator-2");
        Assert.Equal(ReportOutcome.Recorded, await ReportAsync(world, approver, item));
        var report = (long)(await world.AsSuperuserInDomainAsync(1, "SELECT max(id) FROM content.personal_data_report"))!;

        var own = await ReportsOf(world).RejectAsync(approver, 1, report, Token);
        var another = await ReportsOf(world).RejectAsync(Curator, 1, report, Token);

        Assert.Equal((ReportDecisionOutcome.OwnReport, ReportDecisionOutcome.Decided), (own, another));
        Assert.Equal($"{item}|{Start}|{End}|{approver}|rejected", await world.AsSuperuserInDomainAsync(1, Reports));
    }

    [DatabaseFact]
    public async Task ApprovalThatRanOutReportsNothing()
    {
        await using var world = await ContentWorld.CreateAsync();
        var item = await FoundAsync(world);
        await ExpireAsync(world);

        var refused = await ReportAsync(world, await world.PersonAsync("zqx-curator-2"), item);

        Assert.Equal(ReportOutcome.WithoutGrant, refused);
        Assert.Equal("none", await world.AsSuperuserInDomainAsync(1, Reports));
    }

    /// <summary>An item whose text has the only finding that stopped the export the second curator approved.</summary>
    private static async Task<long> FoundAsync(ContentWorld world)
    {
        var request = await ApprovedAsync(world);
        var item = await world.Writer.AddPseudonymizedItemAsync(1, PseudonymizedTexts.Holding(PseudonymizedTexts.Draw(1)), Token);
        var code = (string)(await world.AsSuperuserInDomainAsync(1, "SELECT code FROM content.item_text WHERE id = @id", ("id", item)))!;
        _ = Assert.Single(await BlockedAsync(world, request, Digest, new FoundStretch("itens.jsonl", 1, 3, Start, End, ResidueKind.MapName) { Code = code }));
        return item;
    }

    private static async Task<ReportOutcome> ReportAsync(ContentWorld world, long person, long item, int start = Start, int end = End)
    {
        var clearance = Assert.NotNull(await new Annotations(world.DataSource, TimeProvider.System, SeededAnnotations.Alike).ClearanceOfAsync(person, 1, item, Token));
        return await ReportsOf(world).RecordAsync(new ReportRequest(person, 1, [new AnnotationSupport(item, 1, start, end, clearance)], ReportMotive.Name), Token);
    }

    private static PersonalDataReports ReportsOf(ContentWorld world) => new(world.DataSource, TimeProvider.System);
}
