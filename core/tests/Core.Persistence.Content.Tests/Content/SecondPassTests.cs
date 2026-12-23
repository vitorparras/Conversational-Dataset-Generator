using System.Data;
using Core.Persistence.Content;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// The mark of the second pass where it is easy to miss: on a span, only the same span of the same item is marked; two passes of one person at once leave the later one marked; and the
/// load of a restore writes the mark the copy has, and none of its own.
/// </summary>
[Trait("Category", "Database")]
public sealed class SecondPassTests
{
    private const string Marks = "SELECT pg_catalog.string_agg(not_independent::text, ',' ORDER BY id) FROM content.annotation";

    private const string Pass =
        "INSERT INTO content.annotation (domain_id, author_id, taxonomy_version, target_kind, item_id, outcome, categories, principal, principal_derived, axis_values, provenance, "
        + "scope_first_item, scope_last_item, scope_neighbour_read, scope_items_read, support_whole, campaign_id) "
        + "VALUES (1, @author, '" + SeededAnnotations.Version + "', 'item', @item, 'decided', 'zqx-cat-a', 'zqx-cat-a', false, 'zqx-eixo/alto', 'created', @item, @item, false, 1, true, " + SeededAnnotations.OpenCampaign + ")";

    private static readonly string PassOnSpan = Pass
        .Replace("item_id, outcome", "item_id, span_start, span_end, span_unit, outcome", StringComparison.Ordinal)
        .Replace("'item', @item", "'span', @item, 0, 3, 'code-point'", StringComparison.Ordinal);

    private const string ItsEvent =
        "INSERT INTO public.custody_event (actor_person_id, item_kind, item_id, step, reason) "
        + "SELECT @author, 'annotation', max(id), 'annotation_recorded', 'administrative_act' FROM content.annotation";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task OnlyTheSameSpanIsASecondPass()
    {
        await using var world = await WorldAsync();
        var (author, item, elsewhere) = (await world.PersonAsync("zqx-active"), await ItemAsync(world), await ItemAsync(world));

        await OnSpanAsync(world, author, item, (0, 3));
        await OnSpanAsync(world, author, item, (0, 4));
        await OnSpanAsync(world, author, item, (1, 3));
        await OnSpanAsync(world, author, elsewhere, (0, 3));
        await OnSpanAsync(world, author, item, (0, 3));
        _ = await SeededAnnotations.RecordAsync(world.DataSource, 1, author, item);

        Assert.Equal("false,false,false,false,true,false", await MarksAsync(world));
    }

    [DatabaseFact]
    public async Task TwoPassesAtOnceLeaveTheLaterMarked()
    {
        await using var world = await WorldAsync();
        var (author, item) = (await world.PersonAsync("zqx-active"), await ItemAsync(world));

        await using var first = await ContentTransaction.BeginAsync(world.DataSource, ContentActor.Person(author), 1, IsolationLevel.Serializable, Token);
        await ExecuteAsync(first, PassOnSpan, ("author", author), ("item", item));
        await ExecuteAsync(first, ItsEvent, ("author", author));
        var later = OnSpanAsync(world, author, item, (0, 3));
        await Contention.UntilSomeoneWaitsAsync(world, writing: later);
        await first.CommitAsync(Token);
        await later;

        Assert.Equal("false,true", await MarksAsync(world));
    }

    [DatabaseFact]
    public async Task TwoRecordingsOfAnItemAtOnceLeaveOne()
    {
        await using var world = await WorldAsync();
        var (author, item) = (await world.PersonAsync("zqx-active"), await ItemAsync(world));

        await using var first = await ContentTransaction.BeginAsync(world.DataSource, ContentActor.Person(author), 1, IsolationLevel.Serializable, Token);
        await ExecuteAsync(first, Pass, ("author", author), ("item", item));
        await ExecuteAsync(first, ItsEvent, ("author", author));
        var later = SeededAnnotations.TryRecordAsync(world.DataSource, SeededAnnotations.Row(1, author, item));
        await Contention.UntilSomeoneWaitsAsync(world, writing: later);
        await first.CommitAsync(Token);

        Assert.Equal(AnnotationOutcome.ItemNotFound, (await later).Outcome);
        Assert.Equal("false", await MarksAsync(world));
    }

    [DatabaseFact]
    public async Task LoadOfARestoreWritesTheMarkOfTheCopy()
    {
        await using var world = await WorldAsync();
        var (author, item) = (await world.PersonAsync("zqx-active"), await ItemAsync(world));
        _ = await SeededAnnotations.RecordAsync(world.DataSource, 1, author, item);
        _ = await world.AsSuperuserAsync("INSERT INTO public.restore_window (state) VALUES ('opened')");

        _ = await world.AsSuperuserInDomainAsync(1, Pass, ("author", author), ("item", item));

        Assert.Equal("false,false", await MarksAsync(world));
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

    private static async Task OnSpanAsync(ContentWorld world, long author, long item, (int Start, int End) span)
    {
        var clearance = Assert.NotNull(await new Annotations(world.DataSource, TimeProvider.System, SeededAnnotations.Alike).ClearanceOfAsync(author, 1, item, Token));
        var row = SeededAnnotations.Row(1, author, item) with { Span = new AnnotationSpan(span.Start, span.End, clearance) };
        Assert.Equal(AnnotationOutcome.Recorded, (await SeededAnnotations.TryRecordAsync(world.DataSource, row)).Outcome);
    }

    private static async Task<string?> MarksAsync(ContentWorld world) => (string?)await world.AsSuperuserInDomainAsync(1, Marks);

    private static async Task ExecuteAsync(ContentTransaction transaction, string statement, params (string Name, object Value)[] parameters)
    {
        await using var command = transaction.CreateCommand(statement);
        foreach (var (name, value) in parameters)
        {
            _ = command.Parameters.AddWithValue(name, value);
        }

        Assert.Equal(1, await command.ExecuteNonQueryAsync(Token));
    }
}
