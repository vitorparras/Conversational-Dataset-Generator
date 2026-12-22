using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using AngleSharp.Html.Parser;
using Core.Annotation;
using Core.Host.Marking;
using Core.Host.Screens;
using Core.Host.Tests.Annotation;
using Core.Host.Tests.Submissions;
using Core.Persistence.Content;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests.Annotating;

/// <summary>
/// The scope an annotation is recorded with, behind the real gates: the block of the item or the whole material, and what was read of it, derived from what the core opened under the
/// form and never from what the page sends; and the material as a whole annotated with no block chosen, apart from its items.
/// </summary>
[Trait("Category", "Database")]
public sealed partial class AnnotationScopeRouteTests
{
    private const string Scopes =
        "SELECT concat_ws('|', target_kind, coalesce(item_id, batch_id), coalesce(scope_first_item::text, '-'), coalesce(scope_last_item::text, '-'), "
        + "coalesce(scope_neighbour_read::text, '-'), scope_items_read) FROM content.annotation ORDER BY id";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task WholeMaterialIsRecordedWithoutChoosingABlock()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (batch, items) = await world.MaterialAsync("conversation", parts: 6);
        var page = await world.ScreenAsync(items[4], leaving: Token);

        var sent = await world.ScreenAsync(items[4], Marked(OpeningOf(page), MarkingForm.WholeLevel), leaving: Token);

        Assert.Contains("Conversa inteira", page.Page, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.SeeOther, sent.Status);
        Assert.Equal([$"batch|{batch}|-|-|-|0"], await world.ReadAsync(Scopes));
    }

    [DatabaseFact]
    public async Task OnlyTheItemOfAnotherPersonIsMarkedAsOnlyRead()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", parts: 3);
        await world.RemoveAssignmentAsync(items[1]);

        var page = await new HtmlParser().ParseDocumentAsync((await world.ScreenAsync(items[0], leaving: Token)).Page, Token);

        var marked = page.QuerySelectorAll(".paged-list > li").Select(item => item.TextContent.Contains(MaterialText.OnlyRead, StringComparison.Ordinal));
        Assert.Equal([false, true, false], marked);
    }

    [DatabaseFact]
    public async Task ScopeSaysBlockOrWholeAndWhetherTheNeighbourWasRead()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (batch, items) = await world.MaterialAsync("conversation", parts: 6);

        var none = await ReadingAsync(world, items[0]);
        var own = await ReadingAsync(world, items[1], 1);
        var both = await ReadingAsync(world, items[2], 1, 2);
        var whole = await ReadingAsync(world, items[3], 2);
        foreach (var (item, opening, level) in new[]
            { (items[0], none, MarkingForm.ItemLevel), (items[1], own, MarkingForm.ItemLevel), (items[2], both, MarkingForm.ItemLevel), (items[3], whole, MarkingForm.WholeLevel) })
        {
            Assert.Equal(HttpStatusCode.SeeOther, (await world.ScreenAsync(item, Marked(opening, level), leaving: Token)).Status);
        }

        Assert.Equal(
            [
                $"item|{items[0]}|{items[0]}|{items[3]}|false|0",
                $"item|{items[1]}|{items[0]}|{items[3]}|false|4",
                $"item|{items[2]}|{items[0]}|{items[3]}|true|6",
                $"batch|{batch}|-|-|-|2",
            ],
            await world.ReadAsync(Scopes));
    }

    [DatabaseFact]
    public async Task ScopeOnThePageFollowsWhatWasRead()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", parts: 6);
        var first = await world.ScreenAsync(items[1], leaving: Token);

        var block = await OpenBlockAsync(world, items[1], OpeningOf(first), block: 1, readings: 0);
        var next = await OpenBlockAsync(world, items[1], OpeningOf(first), block: 2, readings: 4);

        Assert.Equal(OpeningOf(first), OpeningOf(next));
        Assert.Contains($"bloco 1, {ScopeNote.NeighbourUnread}, 0 de 6 itens lidos.", first.Page, StringComparison.Ordinal);
        Assert.Contains($"bloco 1, {ScopeNote.NeighbourUnread}, 4 de 6 itens lidos.", block.Page, StringComparison.Ordinal);
        Assert.Contains($"bloco 1, {ScopeNote.NeighbourRead}, 6 de 6 itens lidos. No material inteiro: 6 de 6 itens lidos.", next.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task ScopeSentByTheClientIsIgnored()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", parts: 6);
        var (_, form) = await world.OpenAsync(items[4]);
        var label = world.Taxonomy.Label(world.Taxonomy.First);

        var (status, _) = await world.PostWithAsync(items[4], "{\"scope\":{\"first\":1,\"last\":2,\"neighbourRead\":true,\"itemsRead\":6}," + label[1..], form.GetProperty("load").GetString());
        List<KeyValuePair<string, string>> fields = [.. Marked(OpeningOf(await world.ScreenAsync(items[5], leaving: Token)), MarkingForm.ItemLevel), new("escopo", "material"), new(MaterialText.BlockKey, "1")];
        var sent = await world.ScreenAsync(items[5], fields, leaving: Token);

        Assert.Equal((HttpStatusCode.Created, HttpStatusCode.SeeOther), (status, sent.Status));
        Assert.Equal([$"item|{items[4]}|{items[4]}|{items[5]}|false|0", $"item|{items[5]}|{items[4]}|{items[5]}|false|0"], await world.ReadAsync(Scopes));
    }

    [DatabaseFact]
    public async Task AllBlocksDecidedWithoutTheWholeIsNotConcluded()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (batch, items) = await world.MaterialAsync("conversation", parts: 6);

        // With every item recorded, only the draft of the whole still opens the conversation.
        var opening = OpeningOf(await world.ScreenAsync(items[0], leaving: Token));
        Assert.Equal(HttpStatusCode.NoContent, await world.KeepDraftAsync(items[0], Marked(opening, MarkingForm.WholeLevel)));
        foreach (var item in items)
        {
            await RecordAsync(world, item, MarkingForm.ItemLevel);
        }

        var blocks = await StateAsync(world, batch);
        await RecordAsync(world, items[0], MarkingForm.WholeLevel);

        Assert.Equal((MaterialAnnotationState.WholeOpen, MaterialAnnotationState.Concluded), (blocks, await StateAsync(world, batch)));
    }

    [DatabaseFact]
    public async Task NoValidationTakesABlockForTheMaterial()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (batch, items) = await world.MaterialAsync("conversation", parts: 6);

        // The whole first block decided, with every item of the material read: still the block, and the material still partial.
        foreach (var item in items.Take(MaterialBlocks.Size))
        {
            var opening = await ReadingAsync(world, item, 1, 2);
            Assert.Equal(HttpStatusCode.SeeOther, (await world.ScreenAsync(item, Marked(opening, MarkingForm.ItemLevel), leaving: Token)).Status);
        }

        Assert.Equal(MaterialAnnotationState.Partial, await StateAsync(world, batch));
        Assert.Equal(items.Take(MaterialBlocks.Size).Select(item => $"item|{item}|{items[0]}|{items[3]}|true|6"), await world.ReadAsync(Scopes));
    }

    [DatabaseFact]
    public async Task SearchPastTheLimitReadsAndCountsOnlyTheItemsItOpens()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", MaterialBlocks.SearchLimit + 1);
        var opening = OpeningOf(await world.ScreenAsync(items[0], leaving: Token));

        var searched = await world.ScreenAsync(
            items[0],
            [
                new(MaterialText.OpeningKey, opening),
                new(MaterialText.SeenKey, "0"),
                new(MaterialText.BlockKey, "2"),
                new(MaterialText.SearchKey, "zqx-parte"),
                new(MaterialText.ActKey, MaterialText.SearchAct),
            ],
            leaving: Token);

        var sent = await world.ScreenAsync(items[0], Marked(opening, MarkingForm.ItemLevel), leaving: Token);

        // From the second block to the last one: every item but the four of the first.
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.SeeOther), (searched.Status, sent.Status));
        Assert.Contains("nos blocos 2 a 51 de 51", searched.Page, StringComparison.Ordinal);
        Assert.Equal([$"item|{items[0]}|{items[0]}|{items[3]}|true|197"], await world.ReadAsync(Scopes));
        Assert.Equal(["197"], await world.ReadAsync("SELECT count(*)::text FROM public.custody_event WHERE step = 'pseudonymized_text_read' AND actor_person_id IS NOT NULL"));
    }

    [DatabaseFact]
    public async Task BlockSizeChangeKeepsTheRecordedScope()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", parts: 6);

        // Recorded while a block held one item more, which put this one in the first block, and then another by the screen, whose blocks are smaller.
        var former = ReadingScope.OfBlock(items, items[4], items, MaterialBlocks.Size + 1);
        var row = new AnnotationRow(SubmissionWorld.Domain, SubmissionWorld.Person, world.Taxonomy.Version, items[4])
        {
            Scope = new AnnotationScope(former.First, former.Last, former.NeighbourRead, former.ItemsRead),
            UndecidedReason = world.Taxonomy.Reason,
        };
        var recorded = await new Annotations(world.Submissions.DataSource, TimeProvider.System, SeededAnnotations.Alike)
            .RecordAsync(await SeededAnnotations.InOpenCampaignAsync(world.Submissions.DataSource, row), Token);

        await RecordAsync(world, items[5], MarkingForm.ItemLevel);

        Assert.Equal(AnnotationOutcome.Recorded, recorded.Outcome);
        Assert.Equal([$"item|{items[4]}|{items[0]}|{items[4]}|true|6", $"item|{items[5]}|{items[4]}|{items[5]}|false|0"], await world.ReadAsync(Scopes));
    }

    [DatabaseTheory]
    [InlineData("comment", 2)]
    [InlineData("labeled_sequence", 2)]
    [InlineData("document", 1)]
    public async Task MaterialNotAnnotatedAsAWholeOffersAndRecordsNoLevel(string form, int parts)
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync(form, parts);
        var page = await world.ScreenAsync(items[0], leaving: Token);

        var refused = await world.ScreenAsync(items[0], Marked(OpeningOf(page), MarkingForm.WholeLevel), leaving: Token);

        Assert.DoesNotContain($"name=\"{MarkingForm.LevelField}\"", page.Page, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Empty(await world.ReadAsync(Scopes));
    }

    [DatabaseFact]
    public async Task DraftOfTheWholeComesBackAsTheWhole()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("document", parts: 2);
        var fields = Marked(OpeningOf(await world.ScreenAsync(items[0], leaving: Token)), MarkingForm.WholeLevel);

        _ = await world.KeepDraftAsync(items[0], fields);
        var page = (await world.ScreenAsync(items[0], leaving: Token)).Page;

        Assert.Contains($" value=\"{MarkingForm.WholeLevel}\" checked", page, StringComparison.Ordinal);
        Assert.Contains(MarkingForm.Draft, page, StringComparison.Ordinal);
    }

    /// <summary>Opens the form of the item and then the blocks given under it, and answers its opening.</summary>
    private static async Task<string> ReadingAsync(MarkingWorld world, long item, params int[] blocks)
    {
        var page = await world.ScreenAsync(item, leaving: Token);
        var opening = OpeningOf(page);
        foreach (var block in blocks)
        {
            page = await OpenBlockAsync(world, item, opening, block, ReadingsOf(page));
            Assert.Equal((HttpStatusCode.OK, opening), (page.Status, OpeningOf(page)));
        }

        return opening;
    }

    private static Task<Reply> OpenBlockAsync(MarkingWorld world, long item, string opening, int block, long readings) =>
        world.ScreenAsync(
            item,
            [
                new(MaterialText.OpeningKey, opening),
                new(MaterialText.BlockKey, block.ToString(CultureInfo.InvariantCulture)),
                new(MaterialText.SeenKey, readings.ToString(CultureInfo.InvariantCulture)),
            ], leaving: Token);

    private static async Task RecordAsync(MarkingWorld world, long item, string level)
    {
        var sent = await world.ScreenAsync(item, Marked(OpeningOf(await world.ScreenAsync(item, leaving: Token)), level), leaving: Token);
        Assert.Equal(HttpStatusCode.SeeOther, sent.Status);
    }

    private static async Task<MaterialAnnotationState> StateAsync(MarkingWorld world, long batch)
    {
        var counts = await new Assignments(world.Submissions.DataSource).MaterialProgressAsync(SubmissionWorld.Domain, batch, Token);
        return new MaterialAnnotationProgress(counts!.Items, counts.ItemsClosed, counts.ItemDecisions, counts.WholeDecisions).State;
    }

    /// <summary>What the browser sends of a form with one category, its principal and the level given marked.</summary>
    private static List<KeyValuePair<string, string>> Marked(string opening, string level) =>
    [
        new(MarkingForm.OpeningField, opening),
        new(MaterialText.ActKey, MarkingForm.RecordAct),
        new(MarkingForm.LevelField, level),
        new(MarkingForm.ChoiceField, "zqx-cat-a"),
        new(MarkingForm.PrincipalField, "zqx-cat-a"),
        new(MarkingForm.AxisFieldOf("zqx-eixo"), "alto"),
    ];

    private static string OpeningOf(Reply reply) => Assert.Single(Opening().Matches(reply.Page)).Groups[1].Value;

    private static long ReadingsOf(Reply reply) => long.Parse(Readings().Match(reply.Page).Groups[1].Value, CultureInfo.InvariantCulture);

    [GeneratedRegex("name=\"abertura\" value=\"([0-9a-f]{64})\"")]
    private static partial Regex Opening();

    [GeneratedRegex("name=\"leituras\" value=\"([0-9]+)\"")]
    private static partial Regex Readings();
}
