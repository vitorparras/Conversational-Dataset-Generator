using System.Globalization;
using System.Net;
using System.Text.Json;
using Core.Host.Endpoints;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests.Annotation;

/// <summary>The reading of an item by its spans, sent whole through the route: recorded at once, empty or not, answered the same when sent again, and refused whole.</summary>
[Trait("Category", "Database")]
public sealed class SpanReadingRouteTests
{
    private const string Text = "zqx um zqx dois zqx fim";

    private const string NoLabel = "{\"tie\":false}";

    private const string Spans =
        "SELECT concat_ws('|', g.id, a.span_start, a.span_end, a.principal) FROM content.annotation a JOIN content.span_reading g ON g.id = a.reading_id ORDER BY a.span_start";

    private const string Readings = "SELECT concat_ws('|', id, item_id, coalesce(undecided_reason, '-')) FROM content.span_reading";

    private const string Opened = "SELECT count(*)::text FROM public.custody_event WHERE step = 'pseudonymized_text_read' AND actor_person_id IS NOT NULL";

    [DatabaseFact]
    public async Task SpansAreRecordedTogetherEachWithItsLabelAndTheTextIsOpenedOnce()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (item, load) = await OpenedAsync(world);

        var (status, body) = await PostAsync(world, item, load, Span(world, 7, 15, world.Taxonomy.Last), Span(world, 0, 6, world.Taxonomy.First));

        Assert.Equal((HttpStatusCode.Created, 2), (status, body.GetProperty("spans").GetInt32()));
        Assert.Equal([$"{IdOf(body)}|0|6|{world.Taxonomy.First}", $"{IdOf(body)}|7|15|{world.Taxonomy.Last}"], await world.ReadAsync(Spans));
        Assert.Equal(["1"], await world.ReadAsync(Opened));
    }

    [DatabaseFact]
    public async Task ReadingWithoutSpanIsRecordedAndTheItemLeavesTheQueue()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (item, load) = await OpenedAsync(world);

        var (status, body) = await PostAsync(world, item, load);
        var (another, _) = await PostAsync(world, item, load, Span(world, 0, 6, world.Taxonomy.First));

        Assert.Equal((HttpStatusCode.Created, 0, HttpStatusCode.NotFound), (status, body.GetProperty("spans").GetInt32(), another));
        Assert.Equal([$"{IdOf(body)}|{item}|-"], await world.ReadAsync(Readings));
        Assert.Empty(await world.ReadAsync(Spans));
        Assert.Equal(["0"], await world.ReadAsync(Opened));
    }

    [DatabaseFact]
    public async Task ReadingThatDidNotDecideIsRecordedWithItsReason()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (item, load) = await OpenedAsync(world);

        var (status, body) = await world.PostTargetAsync($"\"item\":{item},\"spans\":[]", $"{{\"undecided\":\"{world.Taxonomy.Reason}\"}}", load);

        Assert.Equal(HttpStatusCode.Created, status);
        Assert.Equal([$"{IdOf(body)}|{item}|{world.Taxonomy.Reason}"], await world.ReadAsync(Readings));
    }

    [DatabaseFact]
    public async Task SameReadingSentAgainInAnotherOrderAnswersAsTheFirst()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (item, load) = await OpenedAsync(world);
        string[] spans = [Span(world, 0, 6, world.Taxonomy.First), Span(world, 7, 15, world.Taxonomy.Last)];

        var first = await PostAsync(world, item, load, spans);
        var again = await PostAsync(world, item, load, spans[1], spans[0]);

        Assert.Equal((HttpStatusCode.Created, HttpStatusCode.Created), (first.Status, again.Status));
        Assert.Equal(first.Body.GetRawText(), again.Body.GetRawText());
        Assert.Equal([$"{IdOf(first.Body)}|{item}|-"], await world.ReadAsync(Readings));
    }

    [DatabaseFact]
    public async Task AnotherReadingWithTheSameFormIsNotAnsweredAsTheFirst()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (item, load) = await OpenedAsync(world);
        var first = await PostAsync(world, item, load, Span(world, 0, 6, world.Taxonomy.First));

        var relabelled = await PostAsync(world, item, load, Span(world, 0, 6, world.Taxonomy.Last));
        var moved = await PostAsync(world, item, load, Span(world, 7, 15, world.Taxonomy.First));

        Assert.Equal((HttpStatusCode.Created, HttpStatusCode.NotFound, HttpStatusCode.NotFound), (first.Status, relabelled.Status, moved.Status));
        Assert.Equal([$"{IdOf(first.Body)}|0|6|{world.Taxonomy.First}"], await world.ReadAsync(Spans));
    }

    [DatabaseFact]
    public async Task OneSpanRefusedRefusesTheWholeReading()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (item, load) = await OpenedAsync(world);
        var good = Span(world, 0, 6, world.Taxonomy.First);

        (string Defect, string[] Spans)[] cases =
            [("SpanOutside", [good, Span(world, 7, 99, world.Taxonomy.First)]), ("SpanRepeated", [good, Span(world, 0, 6, world.Taxonomy.Last)]), ("NoCategory", [good, "{\"start\":7,\"end\":15}"])];
        foreach (var (defect, spans) in cases)
        {
            var (status, body) = await PostAsync(world, item, load, spans);
            Assert.Equal((HttpStatusCode.UnprocessableEntity, defect), (status, body.GetProperty(MarkingEndpoint.Defect).GetString()));
        }

        Assert.Empty(await world.ReadAsync(Readings));
        Assert.Empty(await world.ReadAsync(Spans));
    }

    [DatabaseFact]
    public async Task ReadingOfAnItemNotInMyQueueAnswersAsOneThatDoesNotExist()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (item, load) = await OpenedAsync(world);
        await world.RemoveAssignmentAsync(item);

        var (status, _) = await PostAsync(world, item, load);

        Assert.Equal(HttpStatusCode.NotFound, status);
        Assert.Empty(await world.ReadAsync(Readings));
    }

    [DatabaseFact]
    public async Task SpanSentAloneAsBeforeIsRefusedAndNotTakenForTheWholeItem()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (item, load) = await OpenedAsync(world);

        var (status, _) = await world.PostTargetAsync($"\"item\":{item},\"span\":{{\"start\":0,\"end\":6}}", world.Taxonomy.Label(world.Taxonomy.First), load);

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Empty(await world.ReadAsync(Readings));
    }

    private static async Task<(long Item, string? Load)> OpenedAsync(MarkingWorld world)
    {
        var (_, item) = await world.MaterialAsync("labeled_sequence", Text);
        var (_, form) = await world.OpenAsync(item);
        return (item, form.GetProperty("load").GetString());
    }

    private static Task<(HttpStatusCode Status, JsonElement Body)> PostAsync(MarkingWorld world, long item, string? load, params string[] spans) =>
        world.PostTargetAsync($"\"item\":{item},\"spans\":[{string.Join(',', spans)}]", NoLabel, load);

    private static string Span(MarkingWorld world, int start, int end, string category) => $"{{\"start\":{start},\"end\":{end},{world.Taxonomy.Label(category)[1..]}";

    private static string IdOf(JsonElement body) => body.GetProperty("id").GetInt64().ToString(CultureInfo.InvariantCulture);
}
