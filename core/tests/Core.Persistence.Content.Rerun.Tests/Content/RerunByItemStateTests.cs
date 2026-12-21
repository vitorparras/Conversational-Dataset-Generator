using Core.Persistence.Content;
using Core.Persistence.Content.Reporting;
using Core.Persistence.Content.Rerun;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Reporting;

namespace Core.Persistence.Tests.Content;

/// <summary>What the state of the item decides of its rerun: a confirmed report refuses it, and an item without a pseudonymized text gets its first one even when the sanitized text comes out the same.</summary>
[Trait("Category", "Database")]
public sealed class RerunByItemStateTests : IClassFixture<RerunDatabase>
{
    private const string Sanitized = "texto sanitizado sintetico zqx";

    private readonly RerunDatabase database;

    public RerunByItemStateTests(RerunDatabase database)
    {
        this.database = database;
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task ItemWithAConfirmedReportIsRefusedAndKeepsItsText()
    {
        var rerun = await database.CaseAsync();
        var markers = PseudonymizedTexts.Draw(2);
        var item = Assert.NotNull((await rerun.PseudonymizedAsync(PseudonymizedTexts.Holding(markers[0]))).ItemId);
        Assert.Equal(ItemDecisionOutcome.Decided, await ConfirmAsync(rerun, item, markers[1]));
        var confirmed = await rerun.PseudonymizedTextAsync(item);
        _ = await rerun.RequestAsync();

        var result = await rerun.Resanitizer.ResanitizeAsync(await rerun.TakenAsync(), RerunCase.Rerunning(Sanitized), Token);

        Assert.Equal((RerunOutcome.Refused, RerunRefusal.ReportConfirmed, confirmed), (result.Outcome, result.Refusal, await rerun.PseudonymizedTextAsync(item)));
    }

    [DatabaseFact]
    public async Task SameSanitizedTextStillGivesTheItemItsFirstPseudonymizedOne()
    {
        var rerun = await database.CaseAsync();
        var marker = PseudonymizedTexts.Draw(1);
        var item = await rerun.ItemAsync(Sanitized);
        _ = await rerun.RequestAsync();

        var result = await rerun.Resanitizer.ResanitizeAsync(
            await rerun.TakenAsync(),
            source => RerunCase.Rerunning(Sanitized)(source) with { Pseudonymized = PseudonymizedTexts.PseudonymizedOf(marker), Map = PseudonymizedTexts.Holding(marker).Map },
            Token);

        Assert.Equal((RerunOutcome.Identical, PseudonymizedTexts.PseudonymizedOf(marker)), (result.Outcome, await rerun.PseudonymizedTextAsync(item)));
    }

    /// <summary>Reports the first five code points of the item and confirms the report.</summary>
    private static async Task<ItemDecisionOutcome> ConfirmAsync(RerunCase rerun, long item, string marker)
    {
        await rerun.AssignAsync();
        var author = await rerun.AnnotatorAsync();
        var curator = await rerun.CuratorAsync();
        var clearance = Assert.NotNull(await new Annotations(rerun.Application, TimeProvider.System, SeededAnnotations.Alike).ClearanceOfAsync(author, rerun.DomainId, item, Token));
        _ = await new PersonalDataReports(rerun.Application, TimeProvider.System)
            .RecordAsync(new(author, rerun.DomainId, [new AnnotationSupport(item, 1, 0, 5, clearance)], ReportMotive.Name), Token);
        var items = new ItemReports(rerun.Application, TimeProvider.System);
        var reported = Assert.Single((await items.ReadAsync(ContentActor.Person(curator), rerun.DomainId, item, Token)).Reports);
        return await items.DecideAsync(
            ReportedWorld.ReplacementOver(rerun.Application, rerun.Content), new ItemDecision(curator, rerun.DomainId, item, [ReportedWorld.Confirmed(marker, reported.Id)]), Token);
    }
}
