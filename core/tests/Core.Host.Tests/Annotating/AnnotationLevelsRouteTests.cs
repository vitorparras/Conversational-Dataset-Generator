using System.Net;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Tests.Annotation;
using Core.Persistence.Tests.Fixtures;
using static Core.Host.Tests.Annotating.AnnotationSupportRouteTests;

namespace Core.Host.Tests.Annotating;

/// <summary>
/// The two drafts a person has of the same item behind the real gates, one of the item and one of the whole material: each is kept, joined and ended by itself, and the form opens with the
/// one kept last, says that the other has marks and leads to it, and the other also comes back once that one is recorded.
/// </summary>
[Trait("Category", "Database")]
public sealed class AnnotationLevelsRouteTests
{
    private const string Supports = "SELECT concat_ws('|', item_id, span_start, span_end) FROM content.annotation_support ORDER BY id";

    private const string Targets = "SELECT target_kind FROM content.annotation ORDER BY id";

    private const string Count = "SELECT count(*)::text FROM content.annotation_draft";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RecordingOfOneLevelLeavesTheDraftOfTheOtherTabAndALateSendingIsAddedToIt(bool wholeFirst)
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Parts(2));
        var first = await OpenBlockAsync(world, items[0], await world.ScreenAsync(items[0], leaving: Token), block: 1);
        var other = await OpenBlockAsync(world, items[0], await world.ScreenAsync(items[0], leaving: Token), block: 1);
        _ = await world.KeepDraftAsync(items[0], [.. Draft(first, LevelOf(wholeFirst), items, $"{items[0]}:1"), new(MarkingForm.OrderField, "zqx-primeira:1")]);
        _ = await world.KeepDraftAsync(items[0], [.. Draft(other, LevelOf(!wholeFirst), [items[1]]), new(MarkingForm.OrderField, "zqx-outra:2")]);

        var recorded = await world.ScreenAsync(items[0], Marked(first, LevelOf(wholeFirst), items, $"{items[0]}:1"), leaving: Token);
        var left = await world.ReadDraftsAsync(Count);
        var late = await world.KeepDraftAsync(items[0], [.. Draft(other, LevelOf(!wholeFirst), [items[0]], $"{items[0]}:2"), new(MarkingForm.OrderField, "zqx-outra:1")]);
        var (ended, marks) = (await MarksAsync(world, wholeFirst), await MarksAsync(world, !wholeFirst));
        var second = await world.ScreenAsync(items[0], Marked(other, LevelOf(!wholeFirst), items, $"{items[0]}:2"), leaving: Token);

        Assert.Equal((HttpStatusCode.SeeOther, HttpStatusCode.NoContent, HttpStatusCode.SeeOther), (recorded.Status, late, second.Status));
        Assert.Equal("1", left);
        Assert.Empty(ended);
        Assert.Equal([$"{items[0]}:2"], marks);
        Assert.Equal(wholeFirst ? ["batch", "item"] : ["item", "batch"], await world.ReadAsync(Targets));
        Assert.Equal([$"{items[0]}|0|12", $"{items[0]}|13|23"], await world.ReadAsync(Supports));
        Assert.Equal("0", await world.ReadDraftsAsync(Count));
    }

    [DatabaseTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FormOpensWithTheDraftKeptLastAndTheOtherComesBackOnceThatOneIsRecorded(bool wholeLast)
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Parts(2));
        var one = await OpenBlockAsync(world, items[0], await world.ScreenAsync(items[0], leaving: Token), block: 1);
        var other = await OpenBlockAsync(world, items[0], await world.ScreenAsync(items[0], leaving: Token), block: 1);
        _ = await world.KeepDraftAsync(items[0], Draft(one, LevelOf(!wholeLast), items, $"{items[0]}:1"));
        _ = await world.KeepDraftAsync(items[0], Draft(other, LevelOf(wholeLast), items, $"{items[0]}:2"));

        var opened = await OpenBlockAsync(world, items[0], await world.ScreenAsync(items[0], leaving: Token), block: 1);
        var recorded = await world.ScreenAsync(items[0], Marked(opened, LevelOf(wholeLast), items, $"{items[0]}:2"), leaving: Token);
        var after = await world.ScreenAsync(items[0], leaving: Token);

        Assert.Equal(HttpStatusCode.SeeOther, recorded.Status);
        AssertShows(opened.Page, wholeLast, shown: $"item {items[0]}, frase 2", absent: $"item {items[0]}, frase 1");
        AssertShows(after.Page, !wholeLast, shown: $"item {items[0]}, frase 1", absent: $"item {items[0]}, frase 2");
        Assert.Equal([$"{items[0]}|13|23"], await world.ReadAsync(Supports));
    }

    [DatabaseTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ItemWithMarksAtTheOtherLevelSaysSo(bool wholeLast)
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Parts(2));
        var page = await OpenBlockAsync(world, items[0], await world.ScreenAsync(items[0], leaving: Token), block: 1);
        _ = await world.KeepDraftAsync(items[0], Draft(page, LevelOf(!wholeLast), items, $"{items[0]}:1"));
        _ = await world.KeepDraftAsync(items[0], Draft(page, LevelOf(wholeLast), items, $"{items[0]}:2"));

        var opened = await world.ScreenAsync(items[0], leaving: Token);
        var led = await world.ScreenAsync(items[0], mark: $"{MarkingForm.LevelField}={LevelOf(!wholeLast)}", leaving: Token);

        AssertShows(opened.Page, wholeLast, shown: $"item {items[0]}, frase 2", absent: $"item {items[0]}, frase 1");
        Assert.Contains(LinkTo(items[0], !wholeLast), opened.Page, StringComparison.Ordinal);
        AssertShows(led.Page, !wholeLast, shown: $"item {items[0]}, frase 1", absent: $"item {items[0]}, frase 2");
        Assert.Contains(LinkTo(items[0], wholeLast), led.Page, StringComparison.Ordinal);
    }

    [DatabaseTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FormGivenBackSaysTheOtherLevelHasMarks(bool whole)
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Parts(2));
        var page = await OpenBlockAsync(world, items[0], await world.ScreenAsync(items[0], leaving: Token), block: 1);
        _ = await world.KeepDraftAsync(items[0], Draft(page, LevelOf(!whole), items, $"{items[0]}:1"));

        var refused = await world.ScreenAsync(
            items[0], [.. Marked(page, LevelOf(whole), items).Where(field => field.Key != MarkingForm.ChoiceField)], leaving: Token);

        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Contains($" value=\"{LevelOf(whole)}\" checked", refused.Page, StringComparison.Ordinal);
        Assert.Contains(LinkTo(items[0], !whole), refused.Page, StringComparison.Ordinal);
    }

    [DatabaseTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FormGivenBackDoesNotSpeakOfTheOtherLevelWithoutMarks(bool whole)
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Parts(2));
        var page = await OpenBlockAsync(world, items[0], await world.ScreenAsync(items[0], leaving: Token), block: 1);
        _ = await world.KeepDraftAsync(items[0], Draft(page, LevelOf(!whole), items, $"{items[0]}:1"));
        _ = await world.KeepDraftAsync(items[0], [.. Draft(page, LevelOf(!whole), items).Where(field => field.Key is MarkingForm.OpeningField or MarkingForm.LevelField or SupportList.SeenField)]);

        var refused = await world.ScreenAsync(
            items[0], [.. Marked(page, LevelOf(whole), items).Where(field => field.Key != MarkingForm.ChoiceField)], leaving: Token);

        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Contains($" value=\"{LevelOf(whole)}\" checked", refused.Page, StringComparison.Ordinal);
        Assert.DoesNotContain(MarkingForm.ApartId, refused.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task OtherLevelWithEverythingUnmarkedIsNotSpokenOf()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Parts(2));
        var page = await world.ScreenAsync(items[0], leaving: Token);
        _ = await world.KeepDraftAsync(items[0], Draft(page, MarkingForm.WholeLevel, []));
        _ = await world.KeepDraftAsync(items[0], [.. Draft(page, MarkingForm.WholeLevel, []).Take(2)]);
        _ = await world.KeepDraftAsync(items[0], Draft(page, MarkingForm.ItemLevel, []));

        var opened = await world.ScreenAsync(items[0], leaving: Token);

        Assert.Contains(MarkingForm.Draft, opened.Page, StringComparison.Ordinal);
        Assert.DoesNotContain(MarkingForm.ApartId, opened.Page, StringComparison.Ordinal);
    }

    // The marks of the level asked were recorded or thrown away since the page that led to it was shown.
    [DatabaseFact]
    public async Task LevelAskedWithNoDraftOpensWithTheOneKept()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Parts(2));
        _ = await world.KeepDraftAsync(items[0], Draft(await world.ScreenAsync(items[0], leaving: Token), MarkingForm.WholeLevel, []));

        var led = await world.ScreenAsync(items[0], mark: $"{MarkingForm.LevelField}={MarkingForm.ItemLevel}", leaving: Token);

        Assert.Contains($" value=\"{MarkingForm.WholeLevel}\" checked", led.Page, StringComparison.Ordinal);
        Assert.Contains(MarkingForm.Draft, led.Page, StringComparison.Ordinal);
    }

    // The person marks the message in one block and changes to the whole material in the next one.
    [DatabaseFact]
    public async Task PageThatChangesToTheWholeLeavesTheDraftOfTheItemWhichComesBackAfterTheRecording()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Parts(6));
        var first = await OpenBlockAsync(world, items[0], await world.ScreenAsync(items[0], leaving: Token), block: 1);
        _ = await world.KeepDraftAsync(items[0], [.. Draft(first, MarkingForm.ItemLevel, items.Take(4), $"{items[0]}:1"), new(MarkingForm.OrderField, "zqx-pagina:1")]);
        var second = await OpenBlockAsync(world, items[0], first, block: 2);

        _ = await world.KeepDraftAsync(items[0], [.. Draft(second, MarkingForm.WholeLevel, items.Skip(4), $"{items[4]}:2"), new(MarkingForm.OrderField, "zqx-pagina:2")]);
        var (ofItem, ofMaterial) = (await MarksAsync(world, whole: false), await MarksAsync(world, whole: true));
        var recorded = await world.ScreenAsync(items[0], Marked(second, MarkingForm.WholeLevel, items.Skip(4), $"{items[4]}:2"), leaving: Token);
        var after = await world.ScreenAsync(items[0], leaving: Token);

        Assert.Equal(HttpStatusCode.SeeOther, recorded.Status);
        Assert.Equal([$"{items[0]}:1"], ofItem);
        Assert.Equal([$"{items[0]}:1", $"{items[4]}:2"], ofMaterial);
        Assert.Equal([$"{items[0]}|0|12", $"{items[4]}|13|23"], await world.ReadAsync(Supports));
        AssertShows(after.Page, whole: false, shown: $"item {items[0]}, frase 1", absent: $"item {items[4]}, frase 2");
    }

    // The annotation of the whole is the first thing the server hears of the change, as when the page runs no script, and takes the support of the block the page no longer shows.
    [DatabaseFact]
    public async Task WholeRecordedWithNoSendingOfItBeforeLeavesTheDraftOfTheItem()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Parts(6));
        var first = await OpenBlockAsync(world, items[0], await world.ScreenAsync(items[0], leaving: Token), block: 1);
        _ = await world.KeepDraftAsync(items[0], Draft(first, MarkingForm.ItemLevel, items.Take(4), $"{items[0]}:1"));
        var second = await OpenBlockAsync(world, items[0], first, block: 2);

        var recorded = await world.ScreenAsync(items[0], Marked(second, MarkingForm.WholeLevel, items.Skip(4), $"{items[4]}:2"), leaving: Token);

        Assert.Equal(HttpStatusCode.SeeOther, recorded.Status);
        Assert.Equal([$"{items[0]}|0|12", $"{items[4]}|13|23"], await world.ReadAsync(Supports));
        Assert.Equal([$"{items[0]}:1"], await MarksAsync(world, whole: false));
    }

    // As the page is left, what it had at one level and at the other go at once.
    [DatabaseFact]
    public async Task LateSendingOfTheOtherLevelIsKeptAtItsOwn()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Parts(6));
        var first = await OpenBlockAsync(world, items[0], await world.ScreenAsync(items[0], leaving: Token), block: 1);
        var second = await OpenBlockAsync(world, items[0], first, block: 2);

        _ = await world.KeepDraftAsync(items[0], [.. Draft(second, MarkingForm.WholeLevel, items.Skip(4), $"{items[4]}:1"), new(MarkingForm.OrderField, "zqx-pagina:2")]);
        _ = await world.KeepDraftAsync(items[0], [.. Draft(first, MarkingForm.ItemLevel, items.Take(4), $"{items[0]}:2"), new(MarkingForm.OrderField, "zqx-pagina:1")]);
        var next = await OpenBlockAsync(world, items[0], second, block: 2);

        Assert.Equal([$"{items[4]}:1"], await MarksAsync(world, whole: true));
        Assert.Equal([$"{items[0]}:2"], await MarksAsync(world, whole: false));
        AssertShows(next.Page, whole: true, shown: $"item {items[4]}, frase 1", absent: $"item {items[0]}, frase 2");
    }

    [DatabaseFact]
    public async Task LateSendingOfTheItemIsKeptAfterItsPageRecordedTheWhole()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Parts(2));
        var page = await OpenBlockAsync(world, items[0], await world.ScreenAsync(items[0], leaving: Token), block: 1);
        var recorded = await world.ScreenAsync(items[0], Marked(page, MarkingForm.WholeLevel, items), leaving: Token);

        var late = await world.KeepDraftAsync(items[0], [.. Draft(page, MarkingForm.ItemLevel, items, $"{items[0]}:1"), new(MarkingForm.OrderField, "zqx-pagina:1")]);
        var ofTheWhole = await world.KeepDraftAsync(items[0], [.. Draft(page, MarkingForm.WholeLevel, items, $"{items[0]}:1"), new(MarkingForm.OrderField, "zqx-pagina:2")]);

        Assert.Equal((HttpStatusCode.SeeOther, HttpStatusCode.NoContent, HttpStatusCode.NoContent), (recorded.Status, late, ofTheWhole));
        Assert.Equal([$"{items[0]}:1"], await MarksAsync(world, whole: false));
        Assert.Equal("1", await world.ReadDraftsAsync(Count));
    }

    private static string LinkTo(long item, bool whole) => $"id=\"{MarkingForm.ApartId}\" href=\"{ScreenPaths.MarkingItemOf(item)}?{MarkingForm.LevelField}={LevelOf(whole)}\"";

    private static string LevelOf(bool whole) => whole ? MarkingForm.WholeLevel : MarkingForm.ItemLevel;

    /// <summary>The names of the pieces the draft of the level given keeps; none when there is no draft of it, or it has no piece.</summary>
    private static async Task<string[]> MarksAsync(MarkingWorld world, bool whole)
    {
        var support = await world.ReadDraftsAsync(whole ? "SELECT support FROM content.annotation_draft WHERE whole AND support IS NOT NULL" : "SELECT support FROM content.annotation_draft WHERE NOT whole AND support IS NOT NULL");
        return support is null ? [] : [.. support.Split('\n').Select(mark => string.Join(':', mark.Split(':').Take(2)))];
    }

    private static void AssertShows(string page, bool whole, string shown, string absent)
    {
        Assert.Contains(MarkingForm.Draft, page, StringComparison.Ordinal);
        Assert.Contains($" value=\"{LevelOf(whole)}\" checked", page, StringComparison.Ordinal);
        Assert.Contains(shown, page, StringComparison.Ordinal);
        Assert.DoesNotContain(absent, page, StringComparison.Ordinal);
    }
}
