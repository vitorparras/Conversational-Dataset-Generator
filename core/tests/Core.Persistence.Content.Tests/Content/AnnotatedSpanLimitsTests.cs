using System.Data;
using Core.Persistence.Content;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Custody;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// The annotation of a span in the table: its limits come whole, in code points and in order, whoever writes them; and a span and a change of the text written at once never leave a span
/// in force over a text that is not the one it was measured on.
/// </summary>
[Trait("Category", "Database")]
public sealed class AnnotatedSpanLimitsTests
{
    private const string Span =
        "WITH r AS (INSERT INTO content.span_reading (domain_id, author_id, item_id, campaign_id, taxonomy_version) VALUES (1, @author, @item, " + SeededAnnotations.OpenCampaign + ", '" + SeededAnnotations.Version + "') RETURNING id) "
        + "INSERT INTO content.annotation (domain_id, author_id, taxonomy_version, target_kind, item_id, span_start, span_end, span_unit, outcome, categories, principal, principal_derived, "
        + "axis_values, provenance, scope_first_item, scope_last_item, scope_neighbour_read, scope_items_read, support_whole, campaign_id, reading_id) SELECT 1, @author, '" + SeededAnnotations.Version + "', 'span', @item, @start::integer, @end::integer, @unit::text, 'decided', 'zqx-cat-a', 'zqx-cat-a', false, "
        + "'zqx-eixo/alto', 'created', @item, @item, false, 1, true, " + SeededAnnotations.OpenCampaign + ", r.id FROM r";

    private const string ItsEvent =
        "INSERT INTO public.custody_event (actor_person_id, item_kind, item_id, step, reason) "
        + "SELECT @author, 'annotation', max(id), 'annotation_recorded', 'administrative_act' FROM content.annotation";

    private const string EventOfItsReading =
        "INSERT INTO public.custody_event (actor_person_id, item_kind, item_id, step, reason) "
        + "SELECT @author, 'span_reading', max(id), 'reading_recorded', 'administrative_act' FROM content.span_reading";

    private const string Stale =
        "SELECT string_agg((EXISTS (SELECT 1 FROM content.annotation_stale s WHERE s.annotation_id = a.id))::text, ',' ORDER BY a.id) FROM content.annotation a";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseTheory]
    [InlineData(null, 3, "code-point")]
    [InlineData(0, null, "code-point")]
    [InlineData(0, 3, null)]
    [InlineData(null, null, null)]
    [InlineData(0, 3, "utf-16")]
    [InlineData(0, 3, "byte")]
    [InlineData(-1, 3, "code-point")]
    [InlineData(3, 3, "code-point")]
    [InlineData(4, 3, "code-point")]
    public async Task SpanWithoutALimitOrInAnotherUnitIsRefusedByTheDatabase(int? start, int? end, string? unit)
    {
        await using var world = await WorldAsync();
        var (author, item) = (await world.PersonAsync("zqx-active"), await ItemAsync(world));

        var refused = await Assert.ThrowsAsync<PostgresException>(() => WriteAsync(world, author, item, (start, end, unit)));

        Assert.Equal((PostgresErrorCodes.CheckViolation, "annotation_target"), (refused.SqlState, refused.ConstraintName));
    }

    [DatabaseFact]
    public async Task SpanOfTheFirstCodePointIsAccepted()
    {
        await using var world = await WorldAsync();
        var (author, item) = (await world.PersonAsync("zqx-active"), await ItemAsync(world));

        await WriteAsync(world, author, item, (0, 1, "code-point"));

        Assert.Equal("false", await world.AsSuperuserInDomainAsync(1, Stale));
    }

    [DatabaseFact]
    public async Task SpanRecordedWhileTheTextChangesIsNotWritten()
    {
        await using var world = await WorldAsync();
        var (author, curator, item) = (await world.PersonAsync("zqx-active"), await world.PersonAsync("zqx-curator"), await ItemAsync(world));
        var measured = Assert.NotNull(await new Annotations(world.DataSource, TimeProvider.System, SeededAnnotations.Alike).ClearanceOfAsync(author, 1, item, Token));

        await using var changing = await ContentTransaction.BeginAsync(world.DataSource, ContentActor.Person(curator), 1, IsolationLevel.Serializable, Token);
        await ExecuteAsync(changing, ContentWorld.EmptiedEvent, ("id", item));
        await ExecuteAsync(changing, ContentQueries.EmptyItemText, ("id", item));
        var recording = SeededAnnotations.TryRecordAsync(world.DataSource, SeededAnnotations.Row(1, author, item) with { Span = new AnnotationSpan(0, 3, measured) });
        await Contention.UntilSomeoneWaitsAsync(world, writing: recording);
        await changing.CommitAsync(Token);

        Assert.Equal(AnnotationOutcome.TextChanged, (await recording).Outcome);
        Assert.Null(await world.AsSuperuserInDomainAsync(1, Stale));
    }

    [DatabaseFact]
    public async Task TextChangedWhileASpanIsRecordedMarksItStale()
    {
        await using var world = await WorldAsync();
        var (author, curator, item) = (await world.PersonAsync("zqx-active"), await world.PersonAsync("zqx-curator"), await ItemAsync(world));
        var emptying = new ItemEmptying(ContentActor.Person(curator), 1, item, EmptyingMotive.ContractRequirement, "PROT-2026/0846");

        await using var recording = await ContentTransaction.BeginAsync(world.DataSource, ContentActor.Person(author), 1, IsolationLevel.Serializable, Token);
        await ExecuteAsync(recording, Span, ("author", author), ("item", item), ("start", 0), ("end", 3), ("unit", "code-point"));
        await ExecuteAsync(recording, ItsEvent, ("author", author));
        await ExecuteAsync(recording, EventOfItsReading, ("author", author));
        var changing = ConflictRetry.RunAsync(
            () => world.Emptier.EmptyAsync(emptying, Token), result => result.Refusal?.Outcome == CustodyOutcome.Conflict, RetryPlan.Fixed(3, TimeSpan.FromMilliseconds(50)), Token);
        await Contention.UntilSomeoneWaitsAsync(world, writing: changing);
        await recording.CommitAsync(Token);

        Assert.Equal(EmptyingOutcome.Emptied, (await changing).Outcome);
        Assert.Equal("true", await world.AsSuperuserInDomainAsync(1, Stale));
    }

    private static async Task<ContentWorld> WorldAsync()
    {
        var world = await ContentWorld.CreateAsync();
        await SeededAnnotations.VersionAsync(world.DataSource, 1);
        return world;
    }

    private static async Task<long> ItemAsync(ContentWorld world)
    {
        var item = await world.Writer.AddPseudonymizedItemAsync(1, ItemTexts.PseudonymizedItem("texto bruto zqx", "texto sanitizado zqx", "texto pseudonimizado zqx"), Token);
        await SeededAssignments.EveryoneAsync(world.Database, 1);
        return item;
    }

    private static async Task WriteAsync(ContentWorld world, long author, long item, (int? Start, int? End, string? Unit) span)
    {
        await using var transaction = await ContentTransaction.BeginAsync(world.DataSource, ContentActor.Person(author), 1, Token);
        await ExecuteAsync(
            transaction, Span, ("author", author), ("item", item), ("start", (object?)span.Start ?? DBNull.Value), ("end", (object?)span.End ?? DBNull.Value), ("unit", (object?)span.Unit ?? DBNull.Value));
        await ExecuteAsync(transaction, ItsEvent, ("author", author));
        await ExecuteAsync(transaction, EventOfItsReading, ("author", author));
        await transaction.CommitAsync(Token);
    }

    private static async Task ExecuteAsync(ContentTransaction transaction, string statement, params (string Name, object Value)[] parameters)
    {
        await using var command = transaction.CreateCommand(statement);
        foreach (var (name, value) in parameters)
        {
            _ = command.Parameters.AddWithValue(name, value);
        }

        _ = await command.ExecuteNonQueryAsync(Token);
    }
}
