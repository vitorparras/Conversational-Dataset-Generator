using System.Data;
using Core.Persistence.Content;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// The reading of an item by its spans is recorded whole and once: the spans, the reading and the events of them together, or nothing; with no span it is an answer too, and the item leaves the queue
/// of who read it, where recording it again finds nothing.
/// </summary>
[Trait("Category", "Database")]
public sealed class SpanReadingTests
{
    private const string Readings =
        "SELECT string_agg(concat_ws('|', r.author_id, r.item_id, coalesce(r.undecided_reason, '-'), r.stale_at IS NOT NULL, "
        + "(SELECT coalesce(string_agg(a.span_start || ':' || a.span_end, '+' ORDER BY a.id), 'nenhum') FROM content.annotation a WHERE a.reading_id = r.id)), ',' ORDER BY r.id) FROM content.span_reading r";

    private const string Events =
        "SELECT concat_ws('|', step, item_kind, count(*), count(DISTINCT item_id)) FROM public.custody_event WHERE step IN ('annotation_recorded', 'reading_recorded') GROUP BY step, item_kind ORDER BY step";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task ReadingWithoutSpanCountsAsRead()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var (read, unread) = (await AssignedAsync(world), await AssignedAsync(world));

        var recorded = await RecordAsync(world, await ReadingAsync(world, read));

        Assert.Equal(AnnotationOutcome.Recorded, recorded.Outcome);
        Assert.Equal($"{unread}", await world.MineAsync(world.First));
        Assert.Equal($"{world.First}|{read}|-|f|nenhum", await ReadingsAsync(world));
        Assert.Equal(["reading_recorded|span_reading|1|1"], await EventsAsync(world));
    }

    [DatabaseFact]
    public async Task SpansAreRecordedWithTheirReadingAndAnEventEach()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await AssignedAsync(world);

        // The second span overlaps the first.
        var recorded = await RecordAsync(world, await ReadingAsync(world, item, (0, 3), (1, 4)));

        Assert.Equal(AnnotationOutcome.Recorded, recorded.Outcome);
        Assert.Equal(recorded.Id, await world.Content.AsSuperuserInDomainAsync(1, "SELECT id FROM content.span_reading"));
        Assert.Equal(string.Empty, await world.MineAsync(world.First));
        Assert.Equal($"{world.First}|{item}|-|f|0:3+1:4", await ReadingsAsync(world));
        Assert.Equal(["annotation_recorded|annotation|2|2", "reading_recorded|span_reading|1|1"], await EventsAsync(world));
    }

    [DatabaseFact]
    public async Task ReadingThatDidNotDecideKeepsItsReasonAndHasNoSpan()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await AssignedAsync(world);
        var undecided = await ReadingAsync(world, item);
        undecided = undecided with { Header = undecided.Header with { UndecidedReason = "contexto-insuficiente" } };
        var spanned = await ReadingAsync(world, item, (0, 3));

        var refused = await Assert.ThrowsAsync<PostgresException>(() => RecordAsync(world, spanned with { Header = undecided.Header }));
        var recorded = await RecordAsync(world, undecided);

        Assert.Equal("annotation_with_its_reading", refused.ConstraintName);
        Assert.Equal(AnnotationOutcome.Recorded, recorded.Outcome);
        Assert.Equal($"{world.First}|{item}|contexto-insuficiente|f|nenhum", await ReadingsAsync(world));
    }

    [DatabaseTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ItemReadIsNotRecordedAgain(bool bySpans)
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await AssignedAsync(world);
        var first = await RecordAsync(world, await ReadingAsync(world, item));

        var again = bySpans
            ? await RecordAsync(world, await ReadingAsync(world, item, (0, 3)))
            : await SeededAnnotations.TryRecordAsync(world.Content.DataSource, SeededAnnotations.Row(1, world.First, item));

        Assert.Equal((AnnotationOutcome.Recorded, AnnotationOutcome.ItemNotFound), (first.Outcome, again.Outcome));
        Assert.Equal($"{world.First}|{item}|-|f|nenhum", await ReadingsAsync(world));
        Assert.Equal(["reading_recorded|span_reading|1|1"], await EventsAsync(world));
    }

    [DatabaseFact]
    public async Task TwoReadingsOfAnItemAtOnceLeaveOne()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await AssignedAsync(world);
        var reading = await ReadingAsync(world, item, (1, 4));

        await using var first = await ContentTransaction.BeginAsync(world.Content.DataSource, ContentActor.Person(world.First), 1, IsolationLevel.Serializable, Token);
        _ = await SeededAnnotations.WriteSpanAsync(first, 1, (world.First, item), (0, 3));
        var later = RecordAsync(world, reading);
        await Contention.UntilSomeoneWaitsAsync(world.Content, writing: later);
        await first.CommitAsync(Token);

        Assert.Equal(AnnotationOutcome.ItemNotFound, (await later).Outcome);
        Assert.Equal($"{world.First}|{item}|-|f|0:3", await ReadingsAsync(world));
    }

    [DatabaseFact]
    public async Task ReadingWithNoCampaignOpenIsRefused()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var reading = await ReadingAsync(world, await AssignedAsync(world));
        await SeededCampaigns.CloseAsync(world.Content.Database.AppConnectionString, 1);

        var ofTheClosed = await RecordAsync(world, reading);
        var ofNone = await RecordAsync(world, reading with { Header = reading.Header with { Campaign = null } });

        Assert.Equal((AnnotationOutcome.NoOpenCampaign, AnnotationOutcome.NoOpenCampaign), (ofTheClosed.Outcome, ofNone.Outcome));
        Assert.Null(await ReadingsAsync(world));
    }

    [DatabaseTheory]
    [InlineData("a.reading_id, a.span_start, a.span_end", PostgresErrorCodes.UniqueViolation, "annotation_span_once_in_its_reading")]
    [InlineData("a.reading_id, a.span_start, a.span_end + 1", CustodyStatements.ReversalSqlState, "annotation_with_its_reading")]
    [InlineData("NULL, a.span_start, a.span_end", PostgresErrorCodes.CheckViolation, "annotation_within_a_reading")]
    public async Task SpanIsOfOneReadingAndOnceInIt(string values, string state, string constraint)
    {
        const string Others =
            "domain_id, author_id, taxonomy_version, target_kind, item_id, span_unit, outcome, categories, principal, principal_derived, axis_values, provenance, "
            + "scope_first_item, scope_last_item, scope_neighbour_read, scope_items_read, support_whole, campaign_id";
        await using var world = await AssignmentWorld.CreateAsync();
        Assert.Equal(AnnotationOutcome.Recorded, (await RecordAsync(world, await ReadingAsync(world, await AssignedAsync(world), (0, 3)))).Outcome);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.Content.AsSuperuserInDomainAsync(
            1, $"INSERT INTO content.annotation (reading_id, span_start, span_end, {Others}) SELECT {values}, {Others} FROM content.annotation a"));

        Assert.Equal((state, constraint), (refused.SqlState, refused.ConstraintName));
    }

    [DatabaseTheory]
    [InlineData("UPDATE content.span_reading SET undecided_reason = 'contexto-insuficiente'")]
    [InlineData("UPDATE content.span_reading SET stale_at = now(), item_id = item_id + 1")]
    [InlineData("UPDATE content.span_reading SET stale_at = now(); UPDATE content.span_reading SET stale_at = now()")]
    [InlineData("DELETE FROM content.span_reading")]
    [InlineData("TRUNCATE content.span_reading CASCADE")]
    public async Task ReadingRecordedIsNotChanged(string statement)
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await AssignedAsync(world);
        _ = await RecordAsync(world, await ReadingAsync(world, item));

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.Content.AsSuperuserInDomainAsync(1, statement));

        Assert.Equal(("CE006", "span_reading"), (refused.SqlState, refused.TableName));
        Assert.Equal($"{world.First}|{item}|-|f|nenhum", await ReadingsAsync(world));
    }

    [DatabaseFact]
    public async Task ReadingIsReachedByWhoReadAlone()
    {
        const string Count = "SELECT count(*) FROM content.span_reading";
        await using var world = await AssignmentWorld.CreateAsync();
        _ = await RecordAsync(world, await ReadingAsync(world, await AssignedAsync(world)));

        Assert.Equal((1L, 0L), (await world.AsAsync(ContentActor.Person(world.First), Count), await world.AsAsync(ContentActor.Person(world.Second), Count)));
    }

    private static async Task<long> AssignedAsync(AssignmentWorld world)
    {
        var item = await world.ItemAsync();
        _ = await world.AssignAsync(item, world.First);
        return item;
    }

    /// <summary>The reading of the item by the first person, in the campaign open, with a span of each of the limits given.</summary>
    private static async Task<SpanReading> ReadingAsync(AssignmentWorld world, long item, params (int Start, int End)[] limits)
    {
        var row = await SeededAnnotations.InOpenCampaignAsync(world.Content.DataSource, SeededAnnotations.Row(1, world.First, item));
        var clearance = Assert.NotNull(await Store(world).ClearanceOfAsync(world.First, 1, item, Token));
        return new SpanReading(SeededAnnotations.HeaderOf(row), clearance, [.. limits.Select(span => row with { Span = new AnnotationSpan(span.Start, span.End, clearance) })]);
    }

    private static Task<AnnotationResult> RecordAsync(AssignmentWorld world, SpanReading reading) => Store(world).RecordReadingAsync(reading, Token);

    private static Annotations Store(AssignmentWorld world) => new(world.Content.DataSource, TimeProvider.System, SeededAnnotations.Alike);

    private static async Task<string?> ReadingsAsync(AssignmentWorld world) => await world.Content.AsSuperuserInDomainAsync(1, Readings) as string;

    private static Task<IReadOnlyList<string>> EventsAsync(AssignmentWorld world) => world.Content.Database.FirstColumnAsOwnerAsync(Events);
}
