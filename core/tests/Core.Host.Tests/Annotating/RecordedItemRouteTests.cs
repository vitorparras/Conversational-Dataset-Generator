using System.Net;
using System.Text.RegularExpressions;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Tests.Annotation;
using Core.Host.Tests.Submissions;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests.Annotating;

/// <summary>
/// The item the person already recorded, behind the real gates: no route reaches it nor shows what they decided, not even when it comes back to them; and while a draft of the whole
/// material stands on it, it opens to record the whole and nothing else.
/// </summary>
[Trait("Category", "Database")]
public sealed partial class RecordedItemRouteTests
{
    private const long Nowhere = 999_999;

    private const string Annotations = "SELECT concat_ws('|', target_kind, categories) FROM content.annotation ORDER BY id";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task PreviousDecisionIsReachedByNoRoute()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (opening, load) = await RecordedAsync(world);
        var label = world.Taxonomy.Label(world.Taxonomy.First);

        var (recorded, missing) = (await PagesAsync(world, world.Item, opening), await PagesAsync(world, Nowhere, opening));
        var kept = await world.KeepDraftAsync(world.Item, Marked(new string('a', 64), "zqx-cat-a"));
        var (form, _) = await world.OpenAsync(world.Item);
        var (posted, _) = await world.PostWithAsync(world.Item, label, load);
        var (corrected, _) = await world.PostWithAsync(world.Item, label[..^1] + ",\"corrects\":1}", load);

        Assert.All(recorded, reply => Assert.Equal(HttpStatusCode.NotFound, reply.Status));
        Assert.Equal(missing.Select(reply => Without(reply.Page, Nowhere)), recorded.Select(reply => Without(reply.Page, world.Item)));
        Assert.All([kept, form, posted, corrected], status => Assert.Equal(HttpStatusCode.NotFound, status));
        Assert.Equal(["item|zqx-cat-b"], await world.ReadAsync(Annotations));
    }

    [DatabaseFact]
    public async Task PreviousDecisionIsNotShownWhenTheItemComesBack()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (opening, _) = await RecordedAsync(world);
        await world.ReturnAsync(world.Item);

        var pages = await PagesAsync(world, world.Item, opening);

        Assert.All(pages, reply => Assert.Equal(HttpStatusCode.OK, reply.Status));
        Assert.All(pages, reply => Assert.DoesNotMatch(Chosen(), reply.Page));
        Assert.All(pages, reply => Assert.DoesNotContain(opening, reply.Page, StringComparison.Ordinal));
    }

    [DatabaseFact]
    public async Task ItemRecordedWithADraftOfTheWholeOpensOnlyToRecordTheWhole()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", 2);
        var first = OpeningOf(await world.ScreenAsync(items[0], leaving: Token));
        _ = await world.KeepDraftAsync(items[0], [.. Marked(first, "zqx-cat-a"), new(MarkingForm.LevelField, MarkingForm.WholeLevel)]);
        _ = await world.ScreenAsync(items[0], [.. Marked(first, "zqx-cat-b"), new(MarkingForm.LevelField, MarkingForm.ItemLevel)], leaving: Token);

        var again = await world.ScreenAsync(items[0], leaving: Token);
        _ = await world.ScreenAsync(items[0], [.. Marked(OpeningOf(again), "zqx-cat-a"), new(MarkingForm.LevelField, MarkingForm.ItemLevel)], leaving: Token);
        var afterTheItem = await world.ReadAsync(Annotations);
        var whole = await world.ScreenAsync(
            items[0], [.. Marked(OpeningOf(await world.ScreenAsync(items[0], leaving: Token)), "zqx-cat-a"), new(MarkingForm.LevelField, MarkingForm.WholeLevel)], leaving: Token);
        var closed = await world.ScreenAsync(items[0], leaving: Token);

        Assert.Contains($" value=\"{MarkingForm.WholeLevel}\" checked", again.Page, StringComparison.Ordinal);
        Assert.DoesNotContain($" value=\"{MarkingForm.ItemLevel}\"", again.Page, StringComparison.Ordinal);
        Assert.All(Chosen().Matches(again.Page), choice => Assert.Contains("\"zqx-cat-a\"", choice.Value, StringComparison.Ordinal));
        Assert.Equal(["item|zqx-cat-b"], afterTheItem);
        Assert.Equal((HttpStatusCode.SeeOther, HttpStatusCode.NotFound), (whole.Status, closed.Status));
        Assert.Equal(2, (await world.ReadAsync(Annotations)).Count);
    }

    // The item of the world recorded by its page, and what the page and the route of the program had opened of it.
    private static async Task<(string Opening, string? Load)> RecordedAsync(MarkingWorld world)
    {
        var (_, form) = await world.OpenAsync(world.Item);
        var opening = OpeningOf(await world.ScreenAsync(world.Item, [new(MaterialText.SeenKey, "0")], leaving: Token));
        var sent = await world.ScreenAsync(world.Item, Marked(opening, "zqx-cat-b"), leaving: Token);
        Assert.Equal(HttpStatusCode.SeeOther, sent.Status);
        return (opening, form.GetProperty("load").GetString());
    }

    // Every page of the item, each asked with the opening it was recorded from.
    private static async Task<Reply[]> PagesAsync(MarkingWorld world, long item, string opening) =>
    [
        await world.PageAsync(ScreenPaths.MarkingItemOf(item)),
        await world.PageAsync($"{ScreenPaths.MarkingItemOf(item)}?{MaterialText.OpeningKey}={opening}"),
        await world.PageAsync(ScreenPaths.MarkingItemOf(item), [new(MaterialText.OpeningKey, opening), new(MaterialText.SeenKey, "0")]),
        await world.PageAsync($"{ScreenPaths.MarkingCriteriaOf(item)}?{MaterialText.OpeningKey}={opening}"),
        await world.PageAsync($"{ScreenPaths.MarkingGlossaryOf(item)}?{MaterialText.OpeningKey}={opening}"),
        await world.PageAsync(ScreenPaths.MarkingGlossaryOf(item), [new(GlossaryList.TermKey, "zqx"), new(MaterialText.OpeningKey, opening)]),
    ];

    private static List<KeyValuePair<string, string>> Marked(string opening, string category) =>
    [
        new(MarkingForm.OpeningField, opening),
        new(MaterialText.ActKey, MarkingForm.RecordAct),
        new(MarkingForm.ChoiceField, category),
        new(MarkingForm.PrincipalField, category),
        new(MarkingForm.AxisFieldOf("zqx-eixo"), "alto"),
    ];

    private static string OpeningOf(Reply reply) => Assert.Single(Opening().Matches(reply.Page)).Groups[1].Value;

    private static string Without(string page, long item) => page.Replace(ScreenPaths.MarkingItemOf(item), "/zqx", StringComparison.Ordinal);

    [GeneratedRegex("name=\"abertura\" value=\"([0-9a-f]{64})\"")]
    private static partial Regex Opening();

    [GeneratedRegex("<input[^>]* value=\"zqx-cat-[^>]* checked[^>]*>")]
    private static partial Regex Chosen();
}
