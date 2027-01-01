using System.Globalization;
using System.Net;
using System.Text.Json;
using Core.Host.Endpoints;
using Core.Host.Marking;
using Core.Host.Tests.Submissions;
using Core.Persistence.Tests.Fixtures;
using Core.Tests.Support.Annotation;

namespace Core.Host.Tests.Annotation;

/// <summary>
/// What an annotation is of, through the route: a span measured on the text of the item and kept in code points, refused when it does not mark whole characters of it, when the form
/// of the item is not annotated by span or when the text changed since the form; and a conversation, which is never taken for the message of the same number. Every case runs under
/// each rehearsal taxonomy.
/// </summary>
[Trait("Category", "Database")]
public sealed class AnnotationTargetRouteTests
{
    // Ten indexes of the browser and nine code points: the face takes the indexes 4 and 5.
    private const string Text = "zqx \U0001F600 fim";

    private const string Targets =
        "SELECT concat_ws('|', target_kind, coalesce(item_id::text, '-'), coalesce(batch_id::text, '-'), coalesce(span_start::text, '-'), coalesce(span_end::text, '-'), "
        + "coalesce(span_unit, '-')) FROM content.annotation ORDER BY id";

    private const string Scope = "SELECT concat_ws('|', scope_first_item, scope_last_item, scope_neighbour_read::text, scope_items_read) FROM content.annotation";

    // The label goes inside each span, and beside them only what says nothing.
    private const string NoLabel = "{\"tie\":false}";

    private const string Readings = "SELECT count(*)::text FROM public.custody_event WHERE step = 'pseudonymized_text_read' AND actor_person_id IS NOT NULL";

    [DatabaseTheory]
    [ClassData(typeof(RehearsalFolders))]
    public async Task SpanIsRecordedInCodePointsWithItsReading(string rehearsal)
    {
        await using var world = await MarkingWorld.CreateAsync(rehearsal);
        var (_, item) = await world.MaterialAsync("labeled_sequence", Text);

        var (status, _) = await PostSpanAsync(world, item, (4, 10));

        Assert.Equal(HttpStatusCode.Created, status);
        Assert.Equal([$"span|{item}|-|4|9|code-point"], await world.ReadAsync(Targets));

        // The text opened to check the bounds is a reading recorded, and no item the person read.
        Assert.Equal([$"{item}|{item}|false|0"], await world.ReadAsync(Scope));
        Assert.Equal(["1"], await world.ReadAsync(Readings));
    }

    [DatabaseTheory]
    [ClassData(typeof(RehearsalFolders))]
    public async Task BoundsOutsideInvertedOrInsideAPairAreRefused(string rehearsal)
    {
        await using var world = await MarkingWorld.CreateAsync(rehearsal);
        var (_, item) = await world.MaterialAsync("labeled_sequence", Text);
        ((int Start, int End) Span, string Defect)[] cases =
        [
            ((-1, 3), "SpanOutside"),
            ((0, 11), "SpanOutside"),
            ((3, 3), "SpanInverted"),
            ((6, 4), "SpanInverted"),
            ((5, 8), "SpanInsidePair"),
            ((0, 5), "SpanInsidePair"),
        ];

        foreach (var (span, defect) in cases)
        {
            Assert.Equal((HttpStatusCode.UnprocessableEntity, defect), Refusal(await PostSpanAsync(world, item, span)));
        }

        Assert.Empty(await world.ReadAsync(Targets));
    }

    [DatabaseTheory]
    [ClassData(typeof(RehearsalFolders))]
    public async Task SpanInAFormThatDoesNotAdmitItIsRefused(string rehearsal)
    {
        await using var world = await MarkingWorld.CreateAsync(rehearsal);
        var (_, message) = await world.MaterialAsync("conversation", Text);

        foreach (var item in new[] { message, world.Item })
        {
            Assert.Equal((HttpStatusCode.UnprocessableEntity, "SpanNotAdmitted"), Refusal(await PostSpanAsync(world, item, (0, 3))));
        }

        // Refused by the form alone: no text was opened for it.
        Assert.Equal(["0"], await world.ReadAsync(Readings));
        Assert.Empty(await world.ReadAsync(Targets));
    }

    [DatabaseTheory]
    [ClassData(typeof(RehearsalFolders))]
    public async Task SpanOfATextChangedSinceTheFormIsRefused(string rehearsal)
    {
        await using var world = await MarkingWorld.CreateAsync(rehearsal);
        var (_, item) = await world.MaterialAsync("labeled_sequence", Text);
        var open = long.Parse(Assert.Single(await world.ReadAsync($"SELECT {SeededAnnotations.OpenCampaign}::text")), CultureInfo.InvariantCulture);
        var before = world.Forms.Issue(new ServedForm(SubmissionWorld.Person, SubmissionWorld.Domain, item) { Campaign = open, Clearance = long.MaxValue });
        var without = world.Forms.Issue(new ServedForm(SubmissionWorld.Person, SubmissionWorld.Domain, item) { Campaign = open });

        foreach (var load in new[] { before, without })
        {
            Assert.Equal((HttpStatusCode.UnprocessableEntity, "TextChanged"), Refusal(await world.PostTargetAsync(SpanOf(world, item, (0, 3)), NoLabel, load)));
        }

        Assert.Empty(await world.ReadAsync(Targets));
    }

    [DatabaseTheory]
    [ClassData(typeof(RehearsalFolders))]
    public async Task SpanIsNotRecordedWhenTheTextCannotBeOpened(string rehearsal)
    {
        await using var world = await MarkingWorld.CreateAsync(rehearsal);
        var (_, item) = await world.MaterialAsync("labeled_sequence", Text);
        world.Key.Lost = true;

        var (status, _) = await PostSpanAsync(world, item, (0, 3));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, status);
        Assert.Empty(await world.ReadAsync(Targets));
    }

    [DatabaseTheory]
    [ClassData(typeof(RehearsalFolders))]
    public async Task ConversationIsATargetDistinctFromTheMessage(string rehearsal)
    {
        await using var world = await MarkingWorld.CreateAsync(rehearsal);
        var (conversation, message) = await world.MaterialAsync("conversation", Text);
        var (_, form) = await world.OpenConversationAsync(conversation);

        var (status, _) = await world.PostTargetAsync($"\"conversation\":{conversation}", LabelOf(world), LoadOf(form));
        var (ofMessage, _) = await world.PostAsync(message, LabelOf(world));

        Assert.Equal((HttpStatusCode.Created, HttpStatusCode.Created), (status, ofMessage));
        Assert.Equal([$"batch|-|{conversation}|-|-|-", $"item|{message}|-|-|-|-"], await world.ReadAsync(Targets));
        Assert.Equal(["false", "false"], await world.ReadAsync("SELECT not_independent::text FROM content.annotation ORDER BY id"));
    }

    [DatabaseTheory]
    [ClassData(typeof(RehearsalFolders))]
    public async Task BatchThatIsNoConversationIsNotFound(string rehearsal)
    {
        await using var world = await MarkingWorld.CreateAsync(rehearsal);
        var (sequence, _) = await world.MaterialAsync("labeled_sequence", Text);

        var (opened, _) = await world.OpenConversationAsync(sequence);
        var (posted, _) = await world.PostTargetAsync($"\"conversation\":{sequence}", LabelOf(world), load: null);

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (opened, posted));
    }

    [DatabaseTheory]
    [ClassData(typeof(RehearsalFolders))]
    public async Task ConversationWithNoItemAssignedToMeAnswersAsOneThatDoesNotExist(string rehearsal)
    {
        await using var world = await MarkingWorld.CreateAsync(rehearsal);
        var (conversation, message) = await world.MaterialAsync("conversation", Text);
        var (_, form) = await world.OpenConversationAsync(conversation);
        await world.RemoveAssignmentAsync(message);

        (HttpStatusCode Status, JsonElement Body)[] answers =
            [await world.OpenConversationAsync(conversation), await world.PostTargetAsync($"\"conversation\":{conversation}", LabelOf(world), LoadOf(form))];
        (HttpStatusCode Status, JsonElement Body)[] missing = [await world.OpenConversationAsync(999_999), await world.PostTargetAsync("\"conversation\":999999", LabelOf(world), load: null)];

        Assert.All(answers, answer => Assert.Equal(HttpStatusCode.NotFound, answer.Status));
        Assert.Equal(missing.Select(Detail), answers.Select(Detail));
        Assert.Empty(await world.ReadAsync(Targets));
    }

    [DatabaseTheory]
    [ClassData(typeof(RehearsalFolders))]
    public async Task TargetThatIsNotExactlyOneIsRefused(string rehearsal)
    {
        await using var world = await MarkingWorld.CreateAsync(rehearsal);
        string[] targets = ["\"item\":null", "\"item\":1,\"conversation\":1", "\"conversation\":1,\"spans\":[{\"start\":0,\"end\":3}]"];

        foreach (var target in targets)
        {
            Assert.Equal((HttpStatusCode.UnprocessableEntity, "TargetUnclear"), Refusal(await world.PostTargetAsync(target, LabelOf(world), load: null)));
        }
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body)> PostSpanAsync(MarkingWorld world, long item, (int Start, int End) span)
    {
        var (_, form) = await world.OpenAsync(item);
        return await world.PostTargetAsync(SpanOf(world, item, span), NoLabel, LoadOf(form));
    }

    private static string SpanOf(MarkingWorld world, long item, (int Start, int End) span) =>
        $"\"item\":{item},\"spans\":[{{\"start\":{span.Start},\"end\":{span.End},{LabelOf(world)[1..]}]";

    private static string LabelOf(MarkingWorld world) => world.Taxonomy.Label(world.Taxonomy.First);

    private static string? LoadOf(JsonElement form) => form.GetProperty("load").GetString();

    private static string? Detail((HttpStatusCode Status, JsonElement Body) answer) => answer.Body.GetProperty("detail").GetString();

    private static (HttpStatusCode Status, string? Defect) Refusal((HttpStatusCode Status, JsonElement Body) answer) =>
        (answer.Status, answer.Body.GetProperty(MarkingEndpoint.Defect).GetString());
}
