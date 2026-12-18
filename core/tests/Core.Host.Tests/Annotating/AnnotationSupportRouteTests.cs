using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Tests.Annotation;
using Core.Host.Tests.Submissions;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests.Annotating;

/// <summary>
/// The support marked on the screen behind the real gates: the pieces the server cuts and offers, the marks of one block kept while another is shown, what is recorded with the
/// annotation, and what is refused with the marks given back.
/// </summary>
[Trait("Category", "Database")]
public sealed partial class AnnotationSupportRouteTests
{
    private const string Supports = "SELECT concat_ws('|', item_id, span_start, span_end) FROM content.annotation_support ORDER BY id";

    private const string Wholes = "SELECT support_whole::text FROM content.annotation ORDER BY id";

    private const string Kept = "SELECT support FROM content.annotation_draft";

    // Puts the marks kept under another clearance, as they stay when the text of their item is written again.
    private const string ChangeTheText = "UPDATE content.annotation_draft SET support = regexp_replace(support, ':[0-9]+$', ':999999') RETURNING support";

    // Refuses every draft the application keeps, as a database in conflict does.
    private const string RefuseTheDrafts = """
        CREATE FUNCTION public.zqx_refuse() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'zqx' USING ERRCODE = 'serialization_failure'; END $$;
        CREATE TRIGGER zqx_refuse BEFORE INSERT OR UPDATE ON content.annotation_draft FOR EACH ROW EXECUTE FUNCTION public.zqx_refuse()
        """;

    private const string KeepTheDrafts = "DROP TRIGGER zqx_refuse ON content.annotation_draft";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task WholeMaterialSupportSpansBlocks()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Parts(6));
        var first = await OpenBlockAsync(world, items[0], await world.ScreenAsync(items[0], leaving: Token), block: 1);
        var kept = await world.KeepDraftAsync(items[0], Marked(first, MarkingForm.WholeLevel, items.Take(4), $"{items[1]}:1"));
        var second = await OpenBlockAsync(world, items[0], first, block: 2);

        var sent = await world.ScreenAsync(items[0], Marked(second, MarkingForm.WholeLevel, items.Skip(4), $"{items[4]}:0", $"{items[5]}:2"), leaving: Token);

        Assert.Equal((HttpStatusCode.NoContent, HttpStatusCode.SeeOther), (kept, sent.Status));
        Assert.Contains($"item {items[1]}, frase 1", second.Page, StringComparison.Ordinal);
        Assert.Equal([$"{items[1]}|0|12", $"{items[4]}|0|23", $"{items[5]}|13|23"], await world.ReadAsync(Supports));
        Assert.Equal(["false"], await world.ReadAsync(Wholes));
    }

    [DatabaseFact]
    public async Task SupportUnitsAreMessagesAndSentences()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", ["zqx um. zqx dois! zqx tres", "zqx so uma"]);
        var closed = await world.ScreenAsync(items[0], leaving: Token);

        var block = await OpenBlockAsync(world, items[0], closed, block: 1);

        Assert.Empty(OfferedIn(closed));
        Assert.Equal([$"{items[0]}:0", $"{items[0]}:1", $"{items[0]}:2", $"{items[0]}:3", $"{items[1]}:0"], OfferedIn(block));
    }

    [DatabaseTheory]
    [InlineData("comment", 1)]
    [InlineData("labeled_sequence", 0)]
    public async Task MaterialNotAnnotatedAsAWholeOffersOnlyTheItemAndASequenceOffersNothing(string form, int offered)
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync(form, ["zqx um", "zqx dois"]);

        var block = await OpenBlockAsync(world, items[1], await world.ScreenAsync(items[1], leaving: Token), block: 1);

        Assert.Equal(Enumerable.Repeat($"{items[1]}:0", offered), OfferedIn(block));
        Assert.Contains("zqx um", block.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task NothingMarkedRecordsTheWholeAsTheSupport()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Parts(2));
        var block = await OpenBlockAsync(world, items[0], await world.ScreenAsync(items[0], leaving: Token), block: 1);

        var sent = await world.ScreenAsync(items[0], Marked(block, MarkingForm.ItemLevel, items), leaving: Token);

        Assert.Equal(HttpStatusCode.SeeOther, sent.Status);
        Assert.Equal(["true"], await world.ReadAsync(Wholes));
        Assert.Empty(await world.ReadAsync(Supports));
    }

    [DatabaseFact]
    public async Task SupportOfAnotherItemIsRefusedForTheItemAndGivenBack()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Parts(2));
        var block = await OpenBlockAsync(world, items[0], await world.ScreenAsync(items[0], leaving: Token), block: 1);

        var refused = await world.ScreenAsync(items[0], Marked(block, MarkingForm.ItemLevel, items, $"{items[1]}:1"), leaving: Token);

        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Contains("só vale para o material inteiro", refused.Page, StringComparison.Ordinal);
        Assert.Contains($"item {items[1]}, frase 1", refused.Page, StringComparison.Ordinal);
        Assert.Empty(await world.ReadAsync(Wholes));
    }

    [DatabaseFact]
    public async Task SupportOfATextChangedSinceIsRefusedUntilItIsRemoved()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Parts(2));
        var block = await OpenBlockAsync(world, items[0], await world.ScreenAsync(items[0], leaving: Token), block: 1);
        _ = await world.KeepDraftAsync(items[0], Marked(block, MarkingForm.ItemLevel, items, $"{items[0]}:1"));
        _ = await world.ReadDraftsAsync(ChangeTheText);

        var refused = await world.ScreenAsync(items[0], Marked(block, MarkingForm.ItemLevel, []), leaving: Token);
        var written = await world.ReadAsync(Wholes);
        var removed = await world.ScreenAsync(items[0], [.. Draft(refused, MarkingForm.ItemLevel, []), new(SupportList.RemoveField, $"{items[0]}:1")], leaving: Token);
        var sent = await world.ScreenAsync(items[0], Marked(removed, MarkingForm.ItemLevel, []), leaving: Token);

        Assert.Equal((HttpStatusCode.BadRequest, HttpStatusCode.OK, HttpStatusCode.SeeOther), (refused.Status, removed.Status, sent.Status));
        Assert.Contains(SupportList.Unresolved, refused.Page, StringComparison.Ordinal);
        Assert.Empty(written);
        Assert.Contains(SupportList.Whole, removed.Page, StringComparison.Ordinal);
        Assert.Equal(["true"], await world.ReadAsync(Wholes));
    }

    [DatabaseFact]
    public async Task DraftReopenedTellsTheMarkWhoseTextChangedFromTheOneThatStillHolds()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Parts(2));
        var block = await OpenBlockAsync(world, items[0], await world.ScreenAsync(items[0], leaving: Token), block: 1);
        _ = await world.KeepDraftAsync(items[0], Draft(block, MarkingForm.WholeLevel, items, $"{items[0]}:1", $"{items[1]}:2"));
        _ = await world.ReadDraftsAsync($"UPDATE content.annotation_draft SET support = regexp_replace(support, '^({items[0]}:.*):[0-9]+$', '\\1:999999', 'n') RETURNING support");

        var reopened = await world.ScreenAsync(items[0], leaving: Token);

        var rows = reopened.Page.Split("<li>").Where(row => row.Contains($"name=\"{SupportList.RemoveField}\"", StringComparison.Ordinal)).ToList();
        Assert.Equal([true, false], rows.Select(row => row.Contains(SupportList.Unresolved, StringComparison.Ordinal)));
        Assert.Contains($"item {items[0]}, frase 1", rows[0], StringComparison.Ordinal);
        Assert.Contains($"item {items[1]}, frase 2", rows[1], StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task DraftNotKeptIsSaidInTheNextBlockWithItsMarksUntilOneIsKept()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Parts(6));
        var first = await OpenBlockAsync(world, items[0], await world.ScreenAsync(items[0], leaving: Token), block: 1);
        await world.Submissions.Database.ExecuteAsSuperuserAsync(RefuseTheDrafts);
        var refused = await world.KeepDraftAsync(items[0], Draft(first, MarkingForm.WholeLevel, items.Take(4), $"{items[1]}:1"));

        var second = await OpenBlockAsync(world, items[0], first, block: 2);
        await world.Submissions.Database.ExecuteAsSuperuserAsync(KeepTheDrafts);
        var kept = await world.KeepDraftAsync(items[0], Draft(second, MarkingForm.WholeLevel, items.Skip(4), $"{items[4]}:2"));
        var again = await OpenBlockAsync(world, items[0], second, block: 1);

        Assert.Equal((HttpStatusCode.ServiceUnavailable, HttpStatusCode.NoContent), (refused, kept));
        Assert.DoesNotContain(MaterialText.Unkept, first.Page, StringComparison.Ordinal);
        Assert.Contains(MaterialText.Unkept, second.Page, StringComparison.Ordinal);
        Assert.Contains($"item {items[1]}, frase 1", second.Page, StringComparison.Ordinal);
        Assert.DoesNotContain(MaterialText.Unkept, again.Page, StringComparison.Ordinal);
        Assert.Contains($"item {items[1]}, frase 1", again.Page, StringComparison.Ordinal);
        Assert.Contains($"item {items[4]}, frase 2", again.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task DraftSentWhileTheOneKeptCannotBeReadIsSaidInTheNextBlockWithTheMarksOfBoth()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Parts(6));
        var first = await OpenBlockAsync(world, items[0], await world.ScreenAsync(items[0], leaving: Token), block: 1);
        _ = await world.KeepDraftAsync(items[0], Draft(first, MarkingForm.WholeLevel, [items[0]], $"{items[0]}:1"));
        var failed = await FailingAsync(world, items[0], Draft(first, MarkingForm.WholeLevel, [items[1]], $"{items[1]}:2"));

        var second = await OpenBlockAsync(world, items[0], first, block: 2);

        Assert.Equal(HttpStatusCode.InternalServerError, failed);
        Assert.Contains(MaterialText.Unkept, second.Page, StringComparison.Ordinal);
        Assert.Contains($"item {items[0]}, frase 1", second.Page, StringComparison.Ordinal);
        Assert.Contains($"item {items[1]}, frase 2", second.Page, StringComparison.Ordinal);
    }

    // As the page is left, what it had of one block and of the next go at once.
    [DatabaseFact]
    public async Task LateSendingOfAnotherBlockAddsItsMarksAndChangesNothingElse()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Parts(6));
        var first = await OpenBlockAsync(world, items[0], await world.ScreenAsync(items[0], leaving: Token), block: 1);
        var second = await OpenBlockAsync(world, items[0], first, block: 2);
        var newer = Draft(second, MarkingForm.WholeLevel, items.Skip(4), $"{items[4]}:1");
        var older = Draft(first, MarkingForm.WholeLevel, items.Take(5), $"{items[1]}:1", $"{items[4]}:2");

        _ = await world.KeepDraftAsync(items[0], [.. newer, new(MarkingForm.OrderField, "zqx-pagina:2")]);
        _ = await world.KeepDraftAsync(items[0], [.. older, new(MarkingForm.OrderField, "zqx-pagina:1")]);

        var support = await world.ReadDraftsAsync(Kept);
        Assert.Equal([$"{items[1]}:1", $"{items[4]}:1"], support?.Split('\n').Select(mark => string.Join(':', mark.Split(':').Take(2))));
        Assert.Equal("true", await world.ReadDraftsAsync("SELECT whole::text FROM content.annotation_draft"));
    }

    [DatabaseFact]
    public async Task LateSendingKeepsTheLaterOneThatWasNotKept()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Parts(2));
        var block = await OpenBlockAsync(world, items[0], await world.ScreenAsync(items[0], leaving: Token), block: 1);
        await world.Submissions.Database.ExecuteAsSuperuserAsync(RefuseTheDrafts);
        var newer = await world.KeepDraftAsync(items[0], [.. Draft(block, MarkingForm.WholeLevel, items, $"{items[0]}:1"), new(MarkingForm.OrderField, "zqx-pagina:2")]);
        await world.Submissions.Database.ExecuteAsSuperuserAsync(KeepTheDrafts);

        var older = await world.KeepDraftAsync(items[0], [.. Draft(block, MarkingForm.WholeLevel, items), new(MarkingForm.OrderField, "zqx-pagina:1")]);

        Assert.Equal((HttpStatusCode.ServiceUnavailable, HttpStatusCode.NoContent), (newer, older));
        Assert.StartsWith($"{items[0]}:1:", await world.ReadDraftsAsync(Kept), StringComparison.Ordinal);
        Assert.Equal("true", await world.ReadDraftsAsync("SELECT whole::text FROM content.annotation_draft"));
    }

    [DatabaseFact]
    public async Task MarksOfTheDraftStayWhenThePageOpenedAgainSendsOneThatFails()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Parts(6));
        var before = await OpenBlockAsync(world, items[0], await world.ScreenAsync(items[0], leaving: Token), block: 1);
        _ = await world.KeepDraftAsync(items[0], Draft(before, MarkingForm.WholeLevel, [items[0]], $"{items[0]}:1"));
        var first = await OpenBlockAsync(world, items[0], await world.ScreenAsync(items[0], leaving: Token), block: 1);
        var failed = await FailingAsync(world, items[0], Draft(first, MarkingForm.WholeLevel, [items[1]], $"{items[1]}:2"));

        var second = await OpenBlockAsync(world, items[0], first, block: 2);

        Assert.NotEqual(OpeningOf(before), OpeningOf(first));
        Assert.Equal(HttpStatusCode.InternalServerError, failed);
        Assert.Contains($"item {items[0]}, frase 1", second.Page, StringComparison.Ordinal);
        Assert.Contains($"item {items[1]}, frase 2", second.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task MarksAnotherTabChangedStayChangedWhenTheNextSendingFails()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Parts(6));
        var one = await OpenBlockAsync(world, items[0], await world.ScreenAsync(items[0], leaving: Token), block: 1);
        _ = await world.KeepDraftAsync(items[0], Draft(one, MarkingForm.WholeLevel, [items[0]], $"{items[0]}:1"));
        var other = await OpenBlockAsync(world, items[0], await world.ScreenAsync(items[0], leaving: Token), block: 1);
        _ = await world.KeepDraftAsync(items[0], Draft(other, MarkingForm.WholeLevel, [items[0]], $"{items[0]}:2"));
        var failed = await FailingAsync(world, items[0], Draft(one, MarkingForm.WholeLevel, [items[1]], $"{items[1]}:2"));

        var shown = await world.ScreenAsync(items[0], mark: $"{MaterialText.OpeningKey}={OpeningOf(one)}", leaving: Token);

        Assert.Equal(HttpStatusCode.InternalServerError, failed);
        Assert.Contains($"item {items[0]}, frase 2", shown.Page, StringComparison.Ordinal);
        Assert.Contains($"item {items[1]}, frase 2", shown.Page, StringComparison.Ordinal);
        Assert.DoesNotContain($"item {items[0]}, frase 1", shown.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task DraftNotKeptIsSaidWhenTheRecordingIsRefused()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Parts(2));
        var block = await OpenBlockAsync(world, items[0], await world.ScreenAsync(items[0], leaving: Token), block: 1);
        await world.Submissions.Database.ExecuteAsSuperuserAsync(RefuseTheDrafts);

        var refused = await world.ScreenAsync(items[0], Marked(block, MarkingForm.ItemLevel, items, $"{items[1]}:1"), leaving: Token);

        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Contains(MaterialText.Unkept, refused.Page, StringComparison.Ordinal);
        Assert.Contains($"item {items[1]}, frase 1", refused.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task LateSendingLeavesWhatTheFormRefusedAfterItMarked()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Parts(3));
        var block = await OpenBlockAsync(world, items[0], await world.ScreenAsync(items[0], leaving: Token), block: 1);
        var late = Draft(block, MarkingForm.ItemLevel, items.Skip(1), $"{items[1]}:2", $"{items[2]}:2");
        _ = await world.KeepDraftAsync(items[0], [.. Draft(block, MarkingForm.ItemLevel, [items[0]]), new(MarkingForm.OrderField, "zqx-pagina:9")]);
        var refused = await world.ScreenAsync(items[0], Marked(block, MarkingForm.ItemLevel, items.Take(2), $"{items[1]}:1"), leaving: Token);

        _ = await world.KeepDraftAsync(items[0], [.. late, new(MarkingForm.OrderField, "zqx-pagina:8")]);

        var support = await world.ReadDraftsAsync(Kept);
        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Equal([$"{items[1]}:1", $"{items[2]}:2"], support?.Split('\n').Select(mark => string.Join(':', mark.Split(':').Take(2))));
        Assert.Equal("false", await world.ReadDraftsAsync("SELECT whole::text FROM content.annotation_draft"));
    }

    // The page was loaded again and marked another thing before the sending the network held arrived.
    [DatabaseFact]
    public async Task LateSendingOfThePageBeforeLeavesWhatTheReloadedOneMarked()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Parts(3));
        var before = await OpenBlockAsync(world, items[0], await world.ScreenAsync(items[0], leaving: Token), block: 1);
        var late = Draft(before, MarkingForm.WholeLevel, items.Skip(1), $"{items[1]}:2", $"{items[2]}:2");
        _ = await world.KeepDraftAsync(items[0], [.. Draft(before, MarkingForm.WholeLevel, [items[0]]), new(MarkingForm.OrderField, "zqx-pagina:2")]);
        var reloaded = await OpenBlockAsync(world, items[0], await world.ScreenAsync(items[0], leaving: Token), block: 1);
        _ = await world.KeepDraftAsync(items[0], [.. Draft(reloaded, MarkingForm.WholeLevel, items.Take(2), $"{items[1]}:1"), new(MarkingForm.OrderField, "zqx-outra:1")]);

        _ = await world.KeepDraftAsync(items[0], [.. late, new(MarkingForm.OrderField, "zqx-pagina:1")]);

        var support = await world.ReadDraftsAsync(Kept);
        Assert.NotEqual(OpeningOf(before), OpeningOf(reloaded));
        Assert.Equal([$"{items[1]}:1", $"{items[1]}:2", $"{items[2]}:2"], support?.Split('\n').Select(mark => string.Join(':', mark.Split(':').Take(2))));
        Assert.Equal("true", await world.ReadDraftsAsync("SELECT whole::text FROM content.annotation_draft"));
    }

    [DatabaseFact]
    public async Task MarkOfTheBlockShownThatComesLateIsShownBeforeTheRecording()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Parts(2));
        var before = await OpenBlockAsync(world, items[0], await world.ScreenAsync(items[0], leaving: Token), block: 1);
        var reloaded = await OpenBlockAsync(world, items[0], await world.ScreenAsync(items[0], leaving: Token), block: 1);
        _ = await world.KeepDraftAsync(items[0], [.. Draft(before, MarkingForm.WholeLevel, items, $"{items[1]}:2"), new(MarkingForm.OrderField, "zqx-pagina:1")]);

        var first = await world.ScreenAsync(items[0], Marked(reloaded, MarkingForm.WholeLevel, items, $"{items[0]}:1"), leaving: Token);
        var recorded = await world.ReadAsync(Supports);
        var second = await world.ScreenAsync(items[0], Marked(first, MarkingForm.WholeLevel, items, $"{items[0]}:1", $"{items[1]}:2"), leaving: Token);

        Assert.Equal((HttpStatusCode.Conflict, HttpStatusCode.SeeOther), (first.Status, second.Status));
        Assert.Contains($"item {items[0]}, frase 1", first.Page, StringComparison.Ordinal);
        Assert.Contains($"item {items[1]}, frase 2", first.Page, StringComparison.Ordinal);
        Assert.Empty(recorded);
        Assert.Equal([$"{items[0]}", $"{items[1]}"], (await world.ReadAsync(Supports)).Select(mark => mark.Split('|')[0]));
    }

    // Once another tab recorded, a tab whose next sending fails goes on from no draft, and not from the one that ended.
    [DatabaseFact]
    public async Task SendingThatFailsAfterAnotherTabRecordedBringsNothingOfTheDraftThatEnded()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Parts(6));
        var one = await OpenBlockAsync(world, items[0], await world.ScreenAsync(items[0], leaving: Token), block: 1);
        var other = await OpenBlockAsync(world, items[0], await world.ScreenAsync(items[0], leaving: Token), block: 1);
        _ = await world.KeepDraftAsync(items[0], Draft(one, MarkingForm.WholeLevel, [items[0]], $"{items[0]}:1"));
        var refused = await world.ScreenAsync(items[0], Marked(other, MarkingForm.WholeLevel, [items[0], items[2]], $"{items[2]}:1"), leaving: Token);
        var recorded = await world.ScreenAsync(items[0], Marked(refused, MarkingForm.WholeLevel, [items[0], items[2]], $"{items[2]}:1"), leaving: Token);
        var failed = await FailingAsync(world, items[0], Draft(one, MarkingForm.WholeLevel, [items[1]], $"{items[1]}:2"));

        var shown = await world.ScreenAsync(items[0], mark: $"{MaterialText.OpeningKey}={OpeningOf(one)}", leaving: Token);

        Assert.Equal((HttpStatusCode.Conflict, HttpStatusCode.SeeOther, HttpStatusCode.InternalServerError), (refused.Status, recorded.Status, failed));
        Assert.Contains($"item {items[1]}, frase 2", shown.Page, StringComparison.Ordinal);
        Assert.DoesNotContain($"item {items[0]}, frase 1", shown.Page, StringComparison.Ordinal);
    }

    // One tab marks the message, and the other, which never showed those marks, records the whole material.
    [DatabaseFact]
    public async Task RecordingOfTheWholeLeavesTheDraftOfTheItemAndALateSendingIsAddedToIt()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Parts(2));
        var one = await OpenBlockAsync(world, items[0], await world.ScreenAsync(items[0], leaving: Token), block: 1);
        var other = await OpenBlockAsync(world, items[0], await world.ScreenAsync(items[0], leaving: Token), block: 1);
        _ = await world.KeepDraftAsync(items[0], [.. Draft(one, MarkingForm.ItemLevel, [items[0]], $"{items[0]}:1"), new(MarkingForm.OrderField, "zqx-pagina:2")]);
        var recorded = await world.ScreenAsync(items[0], Marked(other, MarkingForm.WholeLevel, items), leaving: Token);

        _ = await world.KeepDraftAsync(items[0], [.. Draft(one, MarkingForm.ItemLevel, items, $"{items[1]}:1"), new(MarkingForm.OrderField, "zqx-pagina:1")]);

        Assert.Equal(HttpStatusCode.SeeOther, recorded.Status);
        var support = await world.ReadDraftsAsync(Kept);
        Assert.Equal([$"{items[0]}:1", $"{items[1]}:1"], support?.Split('\n').Select(mark => string.Join(':', mark.Split(':').Take(2))));
        Assert.Equal("false", await world.ReadDraftsAsync("SELECT whole::text FROM content.annotation_draft"));
    }

    [DatabaseFact]
    public async Task LateSendingOfThePageBeforeTakesWithItWhatTheReloadedOneCouldNotKeep()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Parts(2));
        var before = await OpenBlockAsync(world, items[0], await world.ScreenAsync(items[0], leaving: Token), block: 1);
        _ = await world.KeepDraftAsync(items[0], [.. Draft(before, MarkingForm.WholeLevel, items), new(MarkingForm.OrderField, "zqx-pagina:2")]);
        var reloaded = await OpenBlockAsync(world, items[0], await world.ScreenAsync(items[0], leaving: Token), block: 1);
        await world.Submissions.Database.ExecuteAsSuperuserAsync(RefuseTheDrafts);
        var refused = await world.KeepDraftAsync(items[0], [.. Draft(reloaded, MarkingForm.WholeLevel, items, $"{items[0]}:1"), new(MarkingForm.OrderField, "zqx-outra:1")]);
        await world.Submissions.Database.ExecuteAsSuperuserAsync(KeepTheDrafts);

        var late = await world.KeepDraftAsync(items[0], [.. Draft(before, MarkingForm.WholeLevel, items, $"{items[0]}:2"), new(MarkingForm.OrderField, "zqx-pagina:1")]);

        Assert.Equal((HttpStatusCode.ServiceUnavailable, HttpStatusCode.NoContent), (refused, late));
        var support = await world.ReadDraftsAsync(Kept);
        Assert.Equal([$"{items[0]}:1"], support?.Split('\n').Select(mark => string.Join(':', mark.Split(':').Take(2))));
        Assert.Equal("true", await world.ReadDraftsAsync("SELECT whole::text FROM content.annotation_draft"));
    }

    [DatabaseFact]
    public async Task LateSendingOfThePageBeforeBringsNoDraftBackAfterTheRecording()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Parts(3));
        var before = await OpenBlockAsync(world, items[0], await world.ScreenAsync(items[0], leaving: Token), block: 1);
        _ = await world.KeepDraftAsync(items[0], [.. Draft(before, MarkingForm.WholeLevel, [items[0]]), new(MarkingForm.OrderField, "zqx-pagina:2")]);
        var reloaded = await OpenBlockAsync(world, items[0], await world.ScreenAsync(items[0], leaving: Token), block: 1);
        var recorded = await world.ScreenAsync(items[0], Marked(reloaded, MarkingForm.WholeLevel, items.Take(1), $"{items[0]}:1"), leaving: Token);

        var late = await world.KeepDraftAsync(items[0], [.. Draft(before, MarkingForm.WholeLevel, items.Skip(1), $"{items[1]}:2"), new(MarkingForm.OrderField, "zqx-pagina:1")]);

        Assert.Equal((HttpStatusCode.SeeOther, HttpStatusCode.NoContent), (recorded.Status, late));
        Assert.Equal("0", await world.ReadDraftsAsync("SELECT count(*)::text FROM content.annotation_draft"));
    }

    [DatabaseFact]
    public async Task RecordingTakesTheMarksOfADraftNotKept()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Parts(6));
        var first = await OpenBlockAsync(world, items[0], await world.ScreenAsync(items[0], leaving: Token), block: 1);
        await world.Submissions.Database.ExecuteAsSuperuserAsync(RefuseTheDrafts);
        _ = await world.KeepDraftAsync(items[0], Draft(first, MarkingForm.WholeLevel, items.Take(4), $"{items[1]}:1"));
        var second = await OpenBlockAsync(world, items[0], first, block: 2);

        var sent = await world.ScreenAsync(items[0], Marked(second, MarkingForm.WholeLevel, items.Skip(4), $"{items[5]}:2"), leaving: Token);

        Assert.Equal(HttpStatusCode.SeeOther, sent.Status);
        Assert.Equal([$"{items[1]}|0|12", $"{items[5]}|13|23"], await world.ReadAsync(Supports));
    }

    [DatabaseTheory]
    [InlineData(MarkingSupport.Most, HttpStatusCode.SeeOther, MarkingSupport.Most)]
    [InlineData(MarkingSupport.Most + 1, HttpStatusCode.BadRequest, 0)]
    public async Task SupportHasALimitOfPieces(int marked, HttpStatusCode answer, int recorded)
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", [string.Join(' ', Parts(1 + (MarkingSupport.Most / 2)))]);
        var block = await OpenBlockAsync(world, items[0], await world.ScreenAsync(items[0], leaving: Token), block: 1);

        var sent = await world.ScreenAsync(
            items[0], Marked(block, MarkingForm.ItemLevel, items, [.. Enumerable.Range(1, marked).Select(sentence => $"{items[0]}:{sentence}")]), leaving: Token);

        Assert.Equal((answer, recorded), (sent.Status, (await world.ReadAsync(Supports)).Count));
        Assert.Equal(recorded == 0, sent.Page.Contains($"passa de {MarkingSupport.Most} trechos", StringComparison.Ordinal));
    }

    [DatabaseFact]
    public async Task RemovalKeepsTheOpeningAndEverythingElseMarkedAndOpensNoText()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Parts(2));
        var block = await OpenBlockAsync(world, items[0], await world.ScreenAsync(items[0], leaving: Token), block: 1);
        var sent = Draft(block, MarkingForm.WholeLevel, items, $"{items[0]}:1", $"{items[1]}:2");

        var removed = await world.ScreenAsync(items[0], [.. sent, new(SupportList.RemoveField, $"{items[0]}:1")], leaving: Token);

        Assert.Equal((HttpStatusCode.OK, OpeningOf(block), ReadingsOf(block)), (removed.Status, OpeningOf(removed), ReadingsOf(removed)));
        Assert.Contains($"item {items[1]}, frase 2", removed.Page, StringComparison.Ordinal);
        Assert.DoesNotContain($"item {items[0]}, frase 1", removed.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("zqx parte", removed.Page, StringComparison.Ordinal);
        Assert.Matches("value=\"zqx-cat-a\"[^>]* checked", removed.Page);
        Assert.Empty(await world.ReadAsync(Wholes));
    }

    [DatabaseFact]
    public async Task MarksNotRecordedComeBackToWhoMarkedThemAndToNobodyElse()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Parts(2));
        var other = await world.SecondPersonAsync();
        var block = await OpenBlockAsync(world, items[0], await world.ScreenAsync(items[0], leaving: Token), block: 1);
        List<KeyValuePair<string, string>> onlySupport = [new(MarkingForm.OpeningField, OpeningOf(block)), new(SupportList.SeenField, $"{items[0]}"), new(SupportList.Field, $"{items[0]}:2")];

        _ = await world.KeepDraftAsync(items[0], onlySupport);
        var mine = await world.ScreenAsync(items[0], leaving: Token);
        var theirs = await world.ScreenAsync(items[0], person: other, leaving: Token);

        Assert.StartsWith($"{items[0]}:2:13:23:", await world.ReadDraftsAsync(Kept), StringComparison.Ordinal);
        Assert.Contains($"item {items[0]}, frase 2", mine.Page, StringComparison.Ordinal);
        Assert.Contains(MarkingForm.Draft, mine.Page, StringComparison.Ordinal);
        Assert.Contains(SupportList.Whole, theirs.Page, StringComparison.Ordinal);
        Assert.DoesNotContain($"item {items[0]}, frase 2", theirs.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task NotDecidingRecordsNoPieceMarkedBefore()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Parts(2));
        var block = await OpenBlockAsync(world, items[0], await world.ScreenAsync(items[0], leaving: Token), block: 1);

        var sent = await world.ScreenAsync(
            items[0],
            [
                .. Marked(block, MarkingForm.ItemLevel, items, $"{items[1]}:1"), new(MarkingForm.UndecidedField, "true"), new(MarkingForm.ReasonField, world.Taxonomy.Reason),
            ], leaving: Token);

        Assert.Equal(HttpStatusCode.SeeOther, sent.Status);
        Assert.Equal(["true"], await world.ReadAsync(Wholes));
        Assert.Empty(await world.ReadAsync(Supports));
    }

    /// <summary>Sends the draft while the one kept cannot be read.</summary>
    private static async Task<HttpStatusCode> FailingAsync(MarkingWorld world, long item, IEnumerable<KeyValuePair<string, string>> draft)
    {
        await world.Submissions.Database.ExecuteAsSuperuserAsync("ALTER TABLE content.annotation_draft RENAME TO zqx_draft");
        var answered = await world.KeepDraftAsync(item, draft);
        await world.Submissions.Database.ExecuteAsSuperuserAsync("ALTER TABLE content.zqx_draft RENAME TO annotation_draft");
        return answered;
    }

    /// <summary>As many texts as asked, each of a sentence of twelve characters and another of ten.</summary>
    internal static string[] Parts(int count) => [.. Enumerable.Range(1, count).Select(part => string.Create(CultureInfo.InvariantCulture, $"zqx parte {part}. zqx fim {part}."))];

    internal static async Task<Reply> OpenBlockAsync(MarkingWorld world, long item, Reply from, int block)
    {
        var opened = await world.ScreenAsync(
            item,
            [
                new(MaterialText.OpeningKey, OpeningOf(from)),
                new(MaterialText.BlockKey, block.ToString(CultureInfo.InvariantCulture)),
                new(MaterialText.SeenKey, ReadingsOf(from)),
            ], leaving: Token);
        Assert.Equal(HttpStatusCode.OK, opened.Status);
        return opened;
    }

    /// <summary>What the browser sends of the form of the page to record it: the items whose text is shown, the pieces marked and a whole label.</summary>
    internal static List<KeyValuePair<string, string>> Marked(Reply page, string level, IEnumerable<long> seen, params string[] pieces) =>
        [.. Draft(page, level, seen, pieces), new(MaterialText.ActKey, MarkingForm.RecordAct)];

    internal static List<KeyValuePair<string, string>> Draft(Reply page, string level, IEnumerable<long> seen, params string[] pieces) =>
    [
        new(MarkingForm.OpeningField, OpeningOf(page)),
        new(MarkingForm.LevelField, level),
        new(MarkingForm.ChoiceField, "zqx-cat-a"),
        new(MarkingForm.PrincipalField, "zqx-cat-a"),
        new(MarkingForm.AxisFieldOf("zqx-eixo"), "alto"),
        .. seen.Select(item => new KeyValuePair<string, string>(SupportList.SeenField, item.ToString(CultureInfo.InvariantCulture))),
        .. pieces.Select(piece => new KeyValuePair<string, string>(SupportList.Field, piece)),
    ];

    private static IEnumerable<string> OfferedIn(Reply page) => Offered().Matches(page.Page).Select(box => box.Groups[1].Value);

    private static string OpeningOf(Reply page) => Assert.Single(Opening().Matches(page.Page)).Groups[1].Value;

    private static string ReadingsOf(Reply page) => Readings().Match(page.Page).Groups[1].Value;

    [GeneratedRegex("name=\"abertura\" value=\"([0-9a-f]{64})\"")]
    private static partial Regex Opening();

    [GeneratedRegex("name=\"leituras\" value=\"([0-9]+)\"")]
    private static partial Regex Readings();

    [GeneratedRegex("name=\"apoio\" value=\"([0-9]+:[0-9]+)\"")]
    private static partial Regex Offered();
}
