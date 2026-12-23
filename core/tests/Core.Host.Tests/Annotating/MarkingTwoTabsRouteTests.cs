using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Core.Host.Screens;
using Core.Host.Tests.Annotation;
using Core.Host.Tests.Submissions;
using Core.Persistence.Content;
using Core.Persistence.Content.Drafting;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests.Annotating;

/// <summary>
/// What becomes of one page of annotation sent from two tabs, twice at once, with fields no page sends, or after its item changed: one annotation at most, the person told which one was
/// recorded, and nothing read twice.
/// </summary>
[Trait("Category", "Database")]
public sealed partial class MarkingTwoTabsRouteTests
{
    private const string Rows = "SELECT concat_ws('|', target_kind, coalesce(categories, '-'), coalesce(undecided_reason, '-')) FROM content.annotation ORDER BY id";

    private const string Kept = "SELECT categories || '|' || coalesce(support, '-') FROM content.annotation_draft";

    private const string Readings = "SELECT count(*)::text FROM public.custody_event WHERE step = 'pseudonymized_text_read' AND actor_person_id IS NOT NULL";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task SecondTabWithOtherMarksIsToldTheItemWasRecordedAndRecordsNothing()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var opening = OpeningOf(await world.ScreenAsync(world.Item, leaving: Token));
        var first = await world.ScreenAsync(world.Item, Marked(opening, "zqx-cat-a"), leaving: Token);

        var second = await world.ScreenAsync(world.Item, Marked(opening, "zqx-cat-b"), leaving: Token);

        Assert.Equal((HttpStatusCode.SeeOther, WorkListScreen.AddressAfter(WorkListScreen.Outcome.Now, opening)), (first.Status, first.Location));
        Assert.Equal((HttpStatusCode.SeeOther, WorkListScreen.AddressAfter(WorkListScreen.Outcome.Before, opening)), (second.Status, second.Location));
        Assert.Equal(["item|zqx-cat-a|-"], await world.ReadAsync(Rows));
    }

    [DatabaseFact]
    public async Task ItemRecordedInOneTabIsToldToTheOtherWhichRecordsNothing()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var one = OpeningOf(await world.ScreenAsync(world.Item, leaving: Token));
        var other = OpeningOf(await world.ScreenAsync(world.Item, leaving: Token));
        _ = await world.ScreenAsync(world.Item, Marked(one, "zqx-cat-a"), leaving: Token);

        var told = await world.ScreenAsync(world.Item, Marked(other, "zqx-cat-b"), leaving: Token);

        Assert.Equal((HttpStatusCode.SeeOther, WorkListScreen.AddressAfter(WorkListScreen.Outcome.Before, one)), (told.Status, told.Location));
        Assert.Equal(["item|zqx-cat-a|-"], await world.ReadAsync(Rows));
    }

    // The draft of the whole material keeps the item open to the person after its recording.
    [DatabaseFact]
    public async Task ItemRecordedWithTheWholeStillToRecordIsToldToTheOtherTab()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", parts: 2);
        var page = await world.ScreenAsync(items[0], leaving: Token);
        var other = OpeningOf(await world.ScreenAsync(items[0], leaving: Token));
        _ = await world.KeepDraftAsync(items[0], AnnotationSupportRouteTests.Draft(page, MarkingForm.WholeLevel, []));
        _ = await world.ScreenAsync(items[0], Marked(OpeningOf(page), "zqx-cat-a"), leaving: Token);

        var told = await world.ScreenAsync(items[0], Marked(other, "zqx-cat-b"), leaving: Token);

        Assert.Equal((HttpStatusCode.SeeOther, WorkListScreen.AddressAfter(WorkListScreen.Outcome.Before, OpeningOf(page))), (told.Status, told.Location));
        Assert.Equal(["item|zqx-cat-a|-"], await world.ReadAsync(Rows));
    }

    [DatabaseFact]
    public async Task ItemSentAtOnceFromTwoTabsIsRecordedByOneAndToldToTheOther()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var one = Marked(OpeningOf(await world.ScreenAsync(world.Item, leaving: Token)), "zqx-cat-a");
        var other = Marked(OpeningOf(await world.ScreenAsync(world.Item, leaving: Token)), "zqx-cat-a");

        var together = await Task.WhenAll(world.ScreenAsync(world.Item, one, leaving: Token), world.ScreenAsync(world.Item, other, leaving: Token));

        var now = Assert.Single(together, reply => reply.Location?.EndsWith("&antes", StringComparison.Ordinal) is false);
        Assert.Equal([now.Location, $"{now.Location}&antes"], together.Select(reply => reply.Location).Order(StringComparer.Ordinal));
        Assert.Equal(["item|zqx-cat-a|-"], await world.ReadAsync(Rows));
    }

    [DatabaseFact]
    public async Task ItemThePersonDidNotRecordStaysAnAddressThatDoesNotExist()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var other = await world.ItemNotAssignedAsync();
        var opening = OpeningOf(await world.ScreenAsync(world.Item, leaving: Token));
        _ = await world.ScreenAsync(world.Item, Marked(opening, "zqx-cat-a"), leaving: Token);

        var sent = await world.ScreenAsync(other, Marked(opening, "zqx-cat-b"), leaving: Token);

        Assert.Equal(HttpStatusCode.NotFound, sent.Status);
    }

    [DatabaseFact]
    public async Task WholeMaterialSentTwiceFromTheSamePageIsRecordedOnce()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", parts: 2);
        var sent = Marked(OpeningOf(await world.ScreenAsync(items[0], leaving: Token)), "zqx-cat-a", MarkingForm.WholeLevel);

        var together = await Task.WhenAll(world.ScreenAsync(items[0], sent, leaving: Token), world.ScreenAsync(items[0], sent, leaving: Token));

        Assert.All(together, reply => Assert.Equal(HttpStatusCode.SeeOther, reply.Status));
        Assert.Equal(["batch|zqx-cat-a|-"], await world.ReadAsync(Rows));
    }

    // Two openings are two readings the person made: both stay, and the later one counts as no independent reading.
    [DatabaseFact]
    public async Task WholeMaterialSentAtOnceFromTwoOpeningsLeavesTheLaterNotIndependent()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", parts: 2);
        var one = Marked(OpeningOf(await world.ScreenAsync(items[0], leaving: Token)), "zqx-cat-a", MarkingForm.WholeLevel);
        var other = Marked(OpeningOf(await world.ScreenAsync(items[0], leaving: Token)), "zqx-cat-a", MarkingForm.WholeLevel);

        var together = await Task.WhenAll(world.ScreenAsync(items[0], one, leaving: Token), world.ScreenAsync(items[0], other, leaving: Token));

        Assert.All(together, reply => Assert.Equal(HttpStatusCode.SeeOther, reply.Status));
        Assert.Equal(["batch|false", "batch|true"], await world.ReadAsync("SELECT target_kind || '|' || not_independent::text FROM content.annotation ORDER BY id"));
    }

    [DatabaseFact]
    public async Task BlockPostedTwiceAtOnceIsReadOnce()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", parts: 4);
        List<KeyValuePair<string, string>> sent =
            [new(MaterialText.OpeningKey, OpeningOf(await world.ScreenAsync(items[0], leaving: Token))), new(MaterialText.BlockKey, "1"), new(MaterialText.SeenKey, "0")];

        var together = await Task.WhenAll(world.ScreenAsync(items[0], sent, leaving: Token), world.ScreenAsync(items[0], sent, leaving: Token));

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], together.Select(reply => reply.Status).Order());
        Assert.Equal(["4"], await world.ReadAsync(Readings));
    }

    [DatabaseFact]
    public async Task ReasonRepeatedOrAnOptionOfAnotherValueRecordsNothing()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var marked = Marked(OpeningOf(await world.ScreenAsync(world.Item, leaving: Token)), "zqx-cat-a");
        KeyValuePair<string, string>[][] added =
        [
            [new(MarkingForm.UndecidedField, MarkingForm.UndecidedValue), .. world.Taxonomy.Reasons.Take(2).Select(reason => new KeyValuePair<string, string>(MarkingForm.ReasonField, reason))],
            [new(MarkingForm.UndecidedField, "false")],
            [new(MarkingForm.UndecidedField, MarkingForm.UndecidedValue), new(MarkingForm.UndecidedField, MarkingForm.UndecidedValue), new(MarkingForm.ReasonField, world.Taxonomy.Reason)],
        ];

        foreach (var fields in added)
        {
            var refused = await world.ScreenAsync(world.Item, [.. marked, .. fields], leaving: Token);

            Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
            Assert.Contains("o que chegou não cabe na taxonomia em vigor", refused.Page, StringComparison.Ordinal);
        }

        Assert.Empty(await world.ReadAsync(Rows));
    }

    // What was decided over the text while it could be read stands; a piece of a text that is gone supports nothing.
    [DatabaseFact]
    public async Task ItemEmptiedAfterTheFormWasOpenedIsRecordedWithoutSupportAndRefusedWithIt()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", ["zqx parte um. zqx fim.", "zqx parte dois."]);
        var page = await world.ScreenAsync(items[0], leaving: Token);
        var block = await world.ScreenAsync(items[0], [new(MaterialText.OpeningKey, OpeningOf(page)), new(MaterialText.BlockKey, "1"), new(MaterialText.SeenKey, "0")], leaving: Token);
        var opening = OpeningOf(block);
        await EmptyAsync(world, items[0]);

        var piece = string.Create(CultureInfo.InvariantCulture, $"{items[0]}:1");
        var supported = await world.ScreenAsync(
            items[0], [.. Marked(opening, "zqx-cat-a"), new(SupportList.SeenField, items[0].ToString(CultureInfo.InvariantCulture)), new(SupportList.Field, piece)], leaving: Token);
        var refused = await world.ReadAsync(Rows);
        var whole = await world.ScreenAsync(items[0], [.. Marked(opening, "zqx-cat-a"), new(SupportList.SeenField, items[0].ToString(CultureInfo.InvariantCulture))], leaving: Token);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.BadRequest, HttpStatusCode.SeeOther), (block.Status, supported.Status, whole.Status));
        Assert.Contains(piece, block.Page, StringComparison.Ordinal);
        Assert.Empty(refused);
        Assert.Equal(["item|zqx-cat-a|-"], await world.ReadAsync(Rows));
    }

    // The one on its way marked a category and a piece of the text, which the form refused does not show: the marks of the two stay.
    [DatabaseFact]
    public async Task FormRefusedIsKeptAsADraftAfterTheOneOnItsWayWithTheMarksOfIt()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var opening = OpeningOf(await world.ScreenAsync(world.Item, leaving: Token));
        var piece = string.Create(CultureInfo.InvariantCulture, $"{world.Item}:1:0:3:1");
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var underWay = world.Opened.KeepingAsync(SubmissionWorld.Person, world.Item, async () =>
        {
            await release.Task;
            var draft = new AnnotationDraft { Categories = "zqx-cat-a", Support = piece };
            return await new AnnotationDrafts(world.Submissions.DataSource, TimeSpan.FromDays(1)).KeepAsync(SubmissionWorld.Domain, SubmissionWorld.Person, world.Item, draft, Token);
        });

        // No axis chosen, which the form refuses.
        var sending = world.ScreenAsync(world.Item, Marked(opening, "zqx-cat-b", axis: null), leaving: Token);
        _ = await Assert.ThrowsAsync<TimeoutException>(() => sending.WaitAsync(TimeSpan.FromSeconds(1), Token));
        var meanwhile = await world.ReadDraftsAsync(Kept);
        release.SetResult();

        Assert.Equal(DraftOutcome.Kept, await underWay);
        Assert.Equal(HttpStatusCode.BadRequest, (await sending).Status);
        Assert.Null(meanwhile);
        Assert.Equal($"zqx-cat-a\nzqx-cat-b|{piece}", await world.ReadDraftsAsync(Kept));
    }

    private static async Task EmptyAsync(MarkingWorld world, long item)
    {
        var curator = await world.SecondPersonAsync("Curadoria do acervo");
        var emptied = await new ContentEmptier(world.Submissions.DataSource).EmptyAsync(
            new ItemEmptying(ContentActor.Person(curator), SubmissionWorld.Domain, item, EmptyingMotive.RemovalRequestedBySubject, "PROT-2026/0097"), Token);
        Assert.Equal(EmptyingOutcome.Emptied, emptied.Outcome);
    }

    /// <summary>What the browser sends of the form to record the one category given, as its principal.</summary>
    private static List<KeyValuePair<string, string>> Marked(string opening, string category, string level = MarkingForm.ItemLevel, string? axis = "alto")
    {
        List<KeyValuePair<string, string>> fields =
        [
            new(MaterialText.ActKey, MarkingForm.RecordAct),
            new(MarkingForm.OpeningField, opening),
            new(MarkingForm.LevelField, level),
            new(MarkingForm.ChoiceField, category),
            new(MarkingForm.PrincipalField, category),
        ];
        if (axis is not null)
        {
            fields.Add(new(MarkingForm.AxisFieldOf("zqx-eixo"), axis));
        }

        return fields;
    }

    private static string OpeningOf(Reply reply) => Assert.Single(Opening().Matches(reply.Page)).Groups[1].Value;

    [GeneratedRegex("name=\"abertura\" value=\"([0-9a-f]{64})\"")]
    private static partial Regex Opening();
}
