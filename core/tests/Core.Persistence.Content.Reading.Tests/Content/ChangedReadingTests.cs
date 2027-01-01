using Core.Persistence.Content;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Content;

/// <summary>A reading by spans of a text that changed is refused whole, and one recorded before the change is marked stale and gives the item back to who read it, who may read it again.</summary>
[Trait("Category", "Database")]
public sealed class ChangedReadingTests(RerunDatabase database) : IClassFixture<RerunDatabase>
{
    private const string Readings =
        "SELECT coalesce(pg_catalog.string_agg(pg_catalog.concat_ws('|', r.stale_at IS NOT NULL, (SELECT pg_catalog.count(*) FROM content.annotation a WHERE a.reading_id = r.id)), ',' ORDER BY r.id), 'nenhuma') FROM content.span_reading r";

    private const string Spans = "SELECT pg_catalog.count(*)::text FROM content.annotation";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseTheory]
    [InlineData(0)]
    [InlineData(2)]
    public async Task ChangedTextRefusesTheWholeReading(int spans)
    {
        var rerun = await database.CaseAsync();
        var (item, author) = await AnnotatedSpanTests.AssignedAsync(rerun, PseudonymizedTexts.Draw(1));
        var reading = await ReadingAsync(rerun, author, item, spans);
        await AnnotatedSpanTests.ChangeTextAsync(rerun);

        var refused = await RecordAsync(rerun, reading);

        Assert.Equal((AnnotationOutcome.TextChanged, null), (refused.Outcome, refused.Id));
        Assert.Equal(("nenhuma", "0"), (await AnnotatedSpanTests.AsPersonAsync(rerun, author, Readings), await AnnotatedSpanTests.AsPersonAsync(rerun, author, Spans)));
    }

    // The first span is measured on the text as it is, and the second on the one before: the first is not kept alone.
    [DatabaseFact]
    public async Task SpanOfTheTextBeforeRefusesTheOthersWithIt()
    {
        var rerun = await database.CaseAsync();
        var (item, author) = await AnnotatedSpanTests.AssignedAsync(rerun, PseudonymizedTexts.Draw(1));
        var before = await ReadingAsync(rerun, author, item, 2);
        await AnnotatedSpanTests.ChangeTextAsync(rerun);
        var now = await ReadingAsync(rerun, author, item, 2);

        var refused = await RecordAsync(rerun, now with { Spans = [now.Spans[0], before.Spans[1]] });

        Assert.Equal((AnnotationOutcome.TextChanged, null), (refused.Outcome, refused.Id));
        Assert.Equal(("nenhuma", "0"), (await AnnotatedSpanTests.AsPersonAsync(rerun, author, Readings), await AnnotatedSpanTests.AsPersonAsync(rerun, author, Spans)));
    }

    [DatabaseFact]
    public async Task TextChangedGivesTheItemBackToWhoReadIt()
    {
        var rerun = await database.CaseAsync();
        var (item, author) = await AnnotatedSpanTests.AssignedAsync(rerun, PseudonymizedTexts.Draw(1));
        var first = await RecordAsync(rerun, await ReadingAsync(rerun, author, item, 2));
        var meanwhile = await RecordAsync(rerun, await ReadingAsync(rerun, author, item, 0));
        await AnnotatedSpanTests.ChangeTextAsync(rerun);

        var again = await RecordAsync(rerun, await ReadingAsync(rerun, author, item, 1));

        Assert.Equal((AnnotationOutcome.Recorded, AnnotationOutcome.ItemNotFound, AnnotationOutcome.Recorded), (first.Outcome, meanwhile.Outcome, again.Outcome));
        Assert.Equal("t|2,f|1", await AnnotatedSpanTests.AsPersonAsync(rerun, author, Readings));
    }

    private static async Task<SpanReading> ReadingAsync(RerunCase rerun, long author, long item, int spans)
    {
        await SeededCampaigns.CoverAsync(rerun.Application.ConnectionString, rerun.DomainId);
        var row = await SeededAnnotations.InOpenCampaignAsync(rerun.Application, SeededAnnotations.Row(rerun.DomainId, author, item));
        var clearance = await AnnotatedSpanTests.ClearanceAsync(rerun, author, item);
        return new SpanReading(
            SeededAnnotations.HeaderOf(row), clearance, [.. Enumerable.Range(1, spans).Select(end => row with { Span = new AnnotationSpan(0, end, clearance) })]);
    }

    private static Task<AnnotationResult> RecordAsync(RerunCase rerun, SpanReading reading) =>
        new Annotations(rerun.Application, TimeProvider.System, SeededAnnotations.Alike).RecordReadingAsync(reading, Token);
}
