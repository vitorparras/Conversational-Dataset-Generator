using Core.Persistence.Content;
using Core.Persistence.Content.Reporting;
using Core.Persistence.Content.Rerun;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Reporting;

/// <summary>The rerun writes the pseudonymized text again from the raw one, which still holds the words a confirmed report replaced, so it refuses the item and says why.</summary>
[Trait("Category", "Database")]
public sealed class ConfirmedReportRerunTests : IClassFixture<RerunDatabase>
{
    private readonly RerunDatabase database;

    public ConfirmedReportRerunTests(RerunDatabase database)
    {
        this.database = database;
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseTheory]
    [InlineData(true, RerunOutcome.Refused, RerunRefusal.ReportConfirmed)]
    [InlineData(false, RerunOutcome.Replaced, null)]
    public async Task ItemWithAConfirmedReportIsRefusedByTheRerun(bool confirmed, RerunOutcome outcome, RerunRefusal? refusal)
    {
        var rerun = await database.CaseAsync();
        var item = Assert.NotNull((await rerun.PseudonymizedAsync(PseudonymizedTexts.Holding(PseudonymizedTexts.Draw(1)))).ItemId);
        await DecidedAsync(rerun, item, confirmed);
        var decided = await rerun.PseudonymizedTextAsync(item);
        var requested = await rerun.RequestAsync();

        var result = await rerun.Resanitizer.ResanitizeAsync(await rerun.TakenAsync(), WrittenAgain, Token);

        Assert.Equal((outcome, refusal), (result.Outcome, result.Refusal));
        Assert.Equal(confirmed, await rerun.PseudonymizedTextAsync(item) == decided);
        Assert.Equal(refusal, (await rerun.ProgressAsync(requested.RerunId!.Value)).Refusals.SingleOrDefault()?.Refusal);
    }

    [DatabaseFact]
    public async Task ReportConfirmedWhileTheRerunPreparesIsNotUndone()
    {
        var rerun = await database.CaseAsync();
        var item = Assert.NotNull((await rerun.PseudonymizedAsync(PseudonymizedTexts.Holding(PseudonymizedTexts.Draw(1)))).ItemId);
        _ = await rerun.RequestAsync();
        string? decided = null;

        var result = await rerun.Resanitizer.ResanitizeAsync(
            await rerun.TakenAsync(),
            async (_, _) =>
            {
                await DecidedAsync(rerun, item, confirmed: true);
                decided = await rerun.PseudonymizedTextAsync(item);
                return source => RerunAnswer.Of(WrittenAgain(source));
            },
            Token);

        Assert.Equal((RerunOutcome.Refused, RerunRefusal.ReportConfirmed), (result.Outcome, result.Refusal));
        Assert.NotNull(decided);
        Assert.Equal(decided, await rerun.PseudonymizedTextAsync(item));
    }

    /// <summary>What the rerun produces: another text, with its pseudonymized text and its map.</summary>
    private static Resanitized WrittenAgain(RerunSource source)
    {
        var marker = PseudonymizedTexts.Draw(1);
        return RerunCase.Rerunning("texto sanitizado de novo zqx")(source) with
        {
            Pseudonymized = PseudonymizedTexts.PseudonymizedOf(marker),
            Map = PseudonymizedTexts.Holding(marker).Map,
        };
    }

    /// <summary>Reports the first five code points of the item and decides it.</summary>
    private static async Task DecidedAsync(RerunCase rerun, long item, bool confirmed)
    {
        await rerun.AssignAsync();
        var author = await rerun.AnnotatorAsync();
        var clearance = Assert.NotNull(await new Annotations(rerun.Application, TimeProvider.System, SeededAnnotations.Alike).ClearanceOfAsync(author, rerun.DomainId, item, Token));
        _ = await new PersonalDataReports(rerun.Application, TimeProvider.System)
            .RecordAsync(new(author, rerun.DomainId, [new AnnotationSupport(item, 1, 0, 5, clearance)], ReportMotive.Name), Token);
        var items = new ItemReports(rerun.Application, TimeProvider.System);
        var curator = await rerun.CuratorAsync();
        var open = Assert.Single((await items.ReadAsync(ContentActor.Person(curator), rerun.DomainId, item, Token)).Reports);
        var marker = PseudonymizedTexts.Draw(1)[0];

        var outcome = await items.DecideAsync(
            ReportedWorld.ReplacementOver(rerun.Application, rerun.Content),
            new ItemDecision(curator, rerun.DomainId, item, [new SpanDecision([open.Id], confirmed ? () => marker : null)]),
            Token);

        Assert.Equal(ItemDecisionOutcome.Decided, outcome);
    }
}
