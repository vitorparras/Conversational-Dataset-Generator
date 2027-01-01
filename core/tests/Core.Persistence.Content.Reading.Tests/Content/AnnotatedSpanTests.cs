using System.Globalization;
using Core.Persistence.Content;
using Core.Persistence.Content.Reading;
using Core.Persistence.Content.Rerun;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// An annotation of a span resolves to the words annotated or fails in sight (requirement 009): the rerun and the emptying change the text, so the database marks the annotation stale
/// beside it, with its limits as they were, and the resolution gives no word of the new text.
/// </summary>
[Trait("Category", "Database")]
public sealed class AnnotatedSpanTests : IClassFixture<RerunDatabase>
{
    // The annotations with their limits, then the ones marked stale, read as the person who wrote them.
    private const string Annotations =
        "SELECT pg_catalog.string_agg(a.target_kind || ':' || coalesce(a.span_start::text, '-') || ':' || coalesce(a.span_end::text, '-') || ':' "
        + "|| (EXISTS (SELECT 1 FROM content.annotation_stale s WHERE s.annotation_id = a.id))::text, ',' ORDER BY a.id) FROM content.annotation a";

    private readonly RerunDatabase database;

    public AnnotatedSpanTests(RerunDatabase database)
    {
        this.database = database;
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task SpanOfTheTextAsItWasReadsTheWordsAnnotated()
    {
        var rerun = await database.CaseAsync();
        var marker = PseudonymizedTexts.Draw(1);
        var (item, author, annotation) = await AnnotatedAsync(rerun, marker, marker[0].Length);

        var read = await ReadAsync(rerun, author, annotation);

        Assert.Equal((AnnotatedSpanOutcome.Read, marker[0], "1"), (read.Outcome, read.Text, await rerun.PseudonymizedReadingsOfAsync(item)));
    }

    [DatabaseFact]
    public async Task TextChangedWhileItIsReadGivesNoText()
    {
        var rerun = await database.CaseAsync();
        var (item, author, annotation) = await AnnotatedAsync(rerun, PseudonymizedTexts.Draw(1), 6);
        await rerun.MarkedStaleWhileReadAsync(item);

        var read = await ReadAsync(rerun, author, annotation);

        Assert.Equal((new AnnotatedSpanRead(AnnotatedSpanOutcome.Stale), "1"), (read, await rerun.PseudonymizedReadingsOfAsync(item)));
    }

    [DatabaseFact]
    public async Task ChangedTextMarksTheSpanStale()
    {
        var rerun = await database.CaseAsync();
        var (item, author, _) = await AnnotatedAsync(rerun, PseudonymizedTexts.Draw(1), 6);
        _ = await SeededAnnotations.RecordAsync(rerun.Application, rerun.DomainId, author, item);
        var before = await AsPersonAsync(rerun, author, Annotations);

        await ChangeTextAsync(rerun);

        // The limits are the ones written, and the annotation of the whole message still points to it.
        Assert.Equal(("span:0:6:false,item:-:-:false", "span:0:6:true,item:-:-:false"), (before, await AsPersonAsync(rerun, author, Annotations)));
    }

    [DatabaseFact]
    public async Task RerunMakesTheSpanStaleAndReturnsNoText()
    {
        var rerun = await database.CaseAsync();
        var (item, author, annotation) = await AnnotatedAsync(rerun, PseudonymizedTexts.Draw(1), 6);
        await ChangeTextAsync(rerun);

        var read = await ReadAsync(rerun, author, annotation);

        // The mark alone answers: the new text is not opened, so no reading of it is recorded.
        Assert.Equal((new AnnotatedSpanRead(AnnotatedSpanOutcome.Stale), "0"), (read, await rerun.PseudonymizedReadingsOfAsync(item)));
    }

    [DatabaseFact]
    public async Task SupportResolvesOrIsStale()
    {
        const string Supports = "SELECT string_agg(concat_ws(':', span_start, span_end, (stale_at IS NOT NULL)::text), ',' ORDER BY id) FROM content.annotation_support";
        var rerun = await database.CaseAsync();
        var marker = PseudonymizedTexts.Draw(1);
        var (item, author) = await SupportedAsync(rerun, marker, marker[0].Length, spanned: 6);
        _ = await SupportedAsync(rerun, PseudonymizedTexts.Draw(1), 5, spanned: 5);
        var support = long.Parse((await AsPersonAsync(rerun, author, "SELECT min(id)::text FROM content.annotation_support"))!, CultureInfo.InvariantCulture);
        var reader = new AnnotatedSpanReader(rerun.Application, rerun.Material, Cut);
        var before = await reader.ReadSupportAsync(ContentActor.Person(author), rerun.DomainId, support, Token);

        await rerun.EmptyAsync(item);

        Assert.Equal((AnnotatedSpanOutcome.Read, marker[0]), (before.Outcome, before.Text));
        Assert.Equal(new AnnotatedSpanRead(AnnotatedSpanOutcome.Stale), await reader.ReadSupportAsync(ContentActor.Person(author), rerun.DomainId, support, Token));
        Assert.Equal(new AnnotatedSpanRead(AnnotatedSpanOutcome.NotFound), await reader.ReadSupportAsync(ContentActor.Person(await rerun.CuratorAsync()), rerun.DomainId, support, Token));
        Assert.Equal($"0:{marker[0].Length}:true,0:5:false", await AsPersonAsync(rerun, author, Supports));
    }

    [DatabaseFact]
    public async Task SupportOfATextRewrittenIsStale()
    {
        var rerun = await database.CaseAsync();
        var (_, author) = await SupportedAsync(rerun, PseudonymizedTexts.Draw(1), 5, spanned: 6);

        await ChangeTextAsync(rerun);

        Assert.Equal(
            "0:5:true",
            await AsPersonAsync(rerun, author, "SELECT string_agg(concat_ws(':', span_start, span_end, (stale_at IS NOT NULL)::text), ',') FROM content.annotation_support"));
    }

    [DatabaseFact]
    public async Task SecondChangeOfTheTextLeavesTheSupportAlreadyStaleAsItWas()
    {
        const string Marks = "SELECT string_agg(concat_ws('|', span_start, span_end, stale_at), ',' ORDER BY id) FROM content.annotation_support";
        var rerun = await database.CaseAsync();
        var (item, author) = await SupportedAsync(rerun, PseudonymizedTexts.Draw(1), 5, spanned: 6);
        await ChangeTextAsync(rerun);
        var mark = await AsPersonAsync(rerun, author, Marks);

        await rerun.EmptyAsync(item);

        Assert.StartsWith("0|5|2", mark, StringComparison.Ordinal);
        Assert.Equal(mark, await AsPersonAsync(rerun, author, Marks));
    }

    [DatabaseFact]
    public async Task EmptiedItemFailsInSightAndKeepsTheAnnotation()
    {
        var rerun = await database.CaseAsync();
        var (item, author, annotation) = await AnnotatedAsync(rerun, PseudonymizedTexts.Draw(1), 6);
        _ = await AnnotatedAsync(rerun, PseudonymizedTexts.Draw(1), 5);

        await rerun.EmptyAsync(item);

        // Only the annotation of the item emptied is stale: the one of the other message still resolves.
        Assert.Equal(new AnnotatedSpanRead(AnnotatedSpanOutcome.Stale), await ReadAsync(rerun, author, annotation));
        Assert.Equal("span:0:6:true,span:0:5:false", await AsPersonAsync(rerun, author, Annotations));
    }

    [DatabaseFact]
    public async Task SecondChangeOfTheTextMarksTheSpanSinceWrittenAndLeavesTheFirstMarkAsItWas()
    {
        const string FirstMark = "SELECT annotation_id || '|' || marked_at FROM content.annotation_stale ORDER BY id LIMIT 1";
        var rerun = await database.CaseAsync();
        var (item, author, _) = await AnnotatedAsync(rerun, PseudonymizedTexts.Draw(1), 6);
        await ChangeTextAsync(rerun);
        var mark = await AsPersonAsync(rerun, author, FirstMark);
        var onTheNewText = SeededAnnotations.Row(rerun.DomainId, author, item) with { Span = new AnnotationSpan(0, 3, await ClearanceAsync(rerun, author, item)) };
        Assert.Equal(AnnotationOutcome.Recorded, (await SeededAnnotations.TryRecordAsync(rerun.Application, onTheNewText)).Outcome);
        Assert.Equal("span:0:6:true,span:0:3:false", await AsPersonAsync(rerun, author, Annotations));

        await rerun.EmptyAsync(item);

        Assert.Equal("span:0:6:true,span:0:3:true", await AsPersonAsync(rerun, author, Annotations));
        Assert.Equal(mark, await AsPersonAsync(rerun, author, FirstMark));
    }

    [DatabaseFact]
    public async Task SpanMeasuredOnATextSinceChangedIsNotRecorded()
    {
        var rerun = await database.CaseAsync();
        var (item, author, _) = await AnnotatedAsync(rerun, PseudonymizedTexts.Draw(1), 6);
        var measured = await ClearanceAsync(rerun, author, item);
        await ChangeTextAsync(rerun);

        var refused = await SeededAnnotations.TryRecordAsync(
            rerun.Application, SeededAnnotations.Row(rerun.DomainId, author, item) with { Span = new AnnotationSpan(0, 3, measured) });

        Assert.Equal((AnnotationOutcome.TextChanged, null), (refused.Outcome, refused.Id));
        Assert.Equal("span:0:6:true", await AsPersonAsync(rerun, author, Annotations));
    }

    [DatabaseFact]
    public async Task SpanOfAnotherPersonIsNotFound()
    {
        var rerun = await database.CaseAsync();
        var (_, author, annotation) = await AnnotatedAsync(rerun, PseudonymizedTexts.Draw(1), 6);
        await ChangeTextAsync(rerun);
        var other = await rerun.CuratorAsync();

        var read = await ReadAsync(rerun, other, annotation);

        Assert.Equal(new AnnotatedSpanRead(AnnotatedSpanOutcome.NotFound), read);
        const string Marks = "SELECT count(*)::text FROM content.annotation_stale";
        Assert.Equal(("1", "0"), (await AsPersonAsync(rerun, author, Marks), await AsPersonAsync(rerun, other, Marks)));
    }

    [DatabaseTheory]
    [InlineData("INSERT INTO content.annotation_stale (domain_id, annotation_id) SELECT domain_id, id FROM content.annotation")]
    [InlineData("UPDATE content.annotation_stale SET marked_at = now()")]
    [InlineData("DELETE FROM content.annotation_stale")]
    public async Task ApplicationNeverWritesTheMark(string statement)
    {
        var rerun = await database.CaseAsync();
        var (_, author, _) = await AnnotatedAsync(rerun, PseudonymizedTexts.Draw(1), 6);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => AsPersonAsync(rerun, author, statement));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
    }

    [DatabaseFact]
    public async Task ConversationThatDoesNotExistIsNotFound()
    {
        var rerun = await database.CaseAsync();
        await SeededAnnotations.VersionAsync(rerun.Application, rerun.DomainId);
        var author = await rerun.AnnotatorAsync();

        var refused = await SeededAnnotations.TryRecordAsync(
            rerun.Application, SeededAnnotations.Row(rerun.DomainId, author, item: null) with { BatchId = long.MaxValue });

        Assert.Equal(AnnotationOutcome.ItemNotFound, refused.Outcome);
    }

    /// <summary>An item whose text begins with the marker, annotated from its first code point up to the end given.</summary>
    private static async Task<(long Item, long Author, long Annotation)> AnnotatedAsync(RerunCase rerun, string[] marker, int end)
    {
        var (item, author) = await AssignedAsync(rerun, marker);
        var span = new AnnotationSpan(0, end, await ClearanceAsync(rerun, author, item));
        var recorded = await SeededAnnotations.TryRecordAsync(rerun.Application, SeededAnnotations.Row(rerun.DomainId, author, item) with { Span = span });
        return (item, author, Assert.NotNull(recorded.Id));
    }

    /// <summary>An item whose text begins with the marker, annotated as a whole, supported by its text from the first code point up to the end given, and then by a span up to the other.</summary>
    private static async Task<(long Item, long Author)> SupportedAsync(RerunCase rerun, string[] marker, int end, int spanned)
    {
        var (item, author) = await AssignedAsync(rerun, marker);
        var support = AnnotationSupport.LinesOf([new AnnotationSupport(item, 1, 0, end, await ClearanceAsync(rerun, author, item))]);
        var recorded = await SeededAnnotations.TryRecordAsync(rerun.Application, SeededAnnotations.Row(rerun.DomainId, author, item) with { Support = support });
        Assert.Equal(AnnotationOutcome.Recorded, recorded.Outcome);
        _ = await SeededAnnotations.RecordSpanAsync(rerun.Application, rerun.DomainId, author, item, (0, spanned));
        return (item, author);
    }

    internal static async Task<(long Item, long Author)> AssignedAsync(RerunCase rerun, string[] marker)
    {
        var item = Assert.NotNull((await rerun.PseudonymizedAsync(PseudonymizedTexts.Holding(marker))).ItemId);
        await rerun.AssignAsync();
        await SeededAnnotations.VersionAsync(rerun.Application, rerun.DomainId);
        return (item, await rerun.AnnotatorAsync());
    }

    internal static async Task<long> ClearanceAsync(RerunCase rerun, long person, long item) =>
        Assert.NotNull(await new Annotations(rerun.Application, TimeProvider.System, SeededAnnotations.Alike).ClearanceOfAsync(person, rerun.DomainId, item, Token));

    /// <summary>Reruns the sanitization of the item of the case with another marker, so that its pseudonymized text is another.</summary>
    internal static async Task ChangeTextAsync(RerunCase rerun)
    {
        _ = await rerun.RequestAsync();
        var marker = PseudonymizedTexts.Draw(1);
        var changed = PseudonymizedTexts.Holding(marker);
        var result = await rerun.Resanitizer.ResanitizeAsync(
            await rerun.TakenAsync(),
            source => RerunCase.Rerunning("texto sanitizado de novo zqx")(source) with { Pseudonymized = PseudonymizedTexts.PseudonymizedOf(marker), Map = changed.Map },
            Token);
        Assert.Equal(RerunOutcome.Replaced, result.Outcome);
    }

    private static Task<AnnotatedSpanRead> ReadAsync(RerunCase rerun, long person, long annotation) =>
        new AnnotatedSpanReader(rerun.Application, rerun.Material, Cut).ReadAsync(ContentActor.Person(person), rerun.DomainId, annotation, Token);

    private static string Cut(string text, int start, int end) => string.Concat(text.EnumerateRunes().Skip(start).Take(end - start));

    internal static async Task<string?> AsPersonAsync(RerunCase rerun, long person, string statement)
    {
        await using var transaction = await ContentTransaction.BeginAsync(rerun.Application, ContentActor.Person(person), rerun.DomainId, Token);
        await using var command = transaction.CreateCommand(statement);
        return (string?)await command.ExecuteScalarAsync(Token);
    }
}
