using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Core.Host.Endpoints;
using Core.Host.Marking;
using Core.Host.Screens;
using Core.Host.Tests.Annotation;
using Core.Host.Tests.Submissions;
using Core.Persistence.Content;
using Core.Persistence.Content.Glossary;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests.Annotating;

/// <summary>
/// The doubt about a word raised from the glossary beside the annotation, behind the real gates: the words the server cuts and offers, the numbers the page sends, what is kept, the
/// reading the chain records, and what is refused with nothing kept.
/// </summary>
[Trait("Category", "Database")]
public sealed partial class DoubtRouteTests
{
    private const string Raised = "SELECT coalesce(string_agg(concat_ws('|', item_id, raised_by), ',' ORDER BY id), '') FROM content.glossary_doubt";

    private const string Readings = "SELECT coalesce(string_agg(item_id::text, ',' ORDER BY sequence), '') FROM public.custody_event WHERE step = 'pseudonymized_text_read' AND actor_person_id IS NOT NULL";

    // A text written again is cleared again, under another number; the words stay here, so that only the number tells the two texts apart.
    private const string ChangeTheText = "UPDATE content.item_cleared SET id = DEFAULT RETURNING 'changed'";

    private static readonly string[] Texts = ["zqxalfa zqxbeta zqxalfa", "zqxgama"];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task DoubtSendsNumbersNeverText()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Texts);
        var listed = await ListedAsync(world, items[0]);

        var typed = await RaiseAsync(world, items[0], listed, "zqxbeta");
        var afterTyped = await world.ReadDraftsAsync(Raised);
        var raised = await RaiseAsync(world, items[0], typed, $"{items[0]}:1");
        var back = await world.GlossaryAsync(items[0], raised.Location!.Split('?')[^1]);

        Assert.Equal([$"{items[0]}:0", $"{items[0]}:1", $"{items[1]}:0"], Choices().Matches(listed.Page).Select(found => found.Groups[1].Value));
        Assert.DoesNotMatch("<textarea|type=\"text\"|type=\"search\"", DoubtForm().Match(listed.Page).Value);
        Assert.Equal((HttpStatusCode.BadRequest, ""), (typed.Status, afterTyped));
        Assert.Equal(HttpStatusCode.SeeOther, raised.Status);
        Assert.Contains(DoubtWords.Raised, back, StringComparison.Ordinal);
        Assert.Contains(OpeningOf(listed), back, StringComparison.Ordinal);
        var doubt = Assert.Single(await OpenAsync(world));
        Assert.Equal(("zqxbeta", items[0]), (doubt.Term, Assert.Single(doubt.Records).ItemId));
    }

    [DatabaseFact]
    public async Task DoubtOnAChangedTextIsRefused()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Texts);
        var listed = await ListedAsync(world, items[0]);
        Assert.Equal("changed", await world.ReadDraftsAsync(ChangeTheText));

        var refused = await RaiseAsync(world, items[0], listed, $"{items[0]}:1");
        var afterRefused = await world.ReadDraftsAsync(Raised);
        var raised = await RaiseAsync(world, items[0], refused, $"{items[0]}:1");

        Assert.Equal((HttpStatusCode.BadRequest, ""), (refused.Status, afterRefused));
        Assert.Contains(DoubtWords.Outdated, refused.Page, StringComparison.Ordinal);
        Assert.Equal(3, Choices().Count(refused.Page));
        Assert.Equal(HttpStatusCode.SeeOther, raised.Status);
        Assert.Equal("zqxbeta", Assert.Single(await OpenAsync(world)).Term);
    }

    [DatabaseFact]
    public async Task DoubtTermIsInNoLogNorAddress()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Texts);

        var raised = await RaiseAsync(world, items[0], await ListedAsync(world, items[0]), $"{items[0]}:1");

        Assert.Equal("zqxbeta", Assert.Single(await OpenAsync(world)).Term);
        Assert.DoesNotContain("zqxbeta", raised.Location!, StringComparison.Ordinal);
        Assert.NotEmpty(world.Log.Lines);
        Assert.DoesNotContain(world.Log.Lines, line => line.Contains("zqxbeta", StringComparison.Ordinal));
        Assert.Empty(await world.ReadAsync("SELECT sequence::text FROM public.custody_event e WHERE row_to_json(e)::text ILIKE '%zqxbeta%'"));
    }

    // Both are refused at the recording, when the term was already cut from the text.
    [DatabaseTheory]
    [InlineData(false, HttpStatusCode.Forbidden)]
    [InlineData(true, HttpStatusCode.ServiceUnavailable)]
    public async Task DoubtTermIsInNoLogWhenTheDoubtIsRefused(bool keyLost, HttpStatusCode said)
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Texts);
        var listed = await ListedAsync(world, items[0]);
        BeforeTheKey(world, 3, () =>
        {
            world.Key.Lost = keyLost;
            return keyLost ? Task.CompletedTask : SeededGrants.RevokeAsync(world.Submissions.Database, SubmissionWorld.Person, SubmissionWorld.NameOf(SubmissionWorld.Domain));
        });

        var refused = await RaiseAsync(world, items[0], listed, $"{items[0]}:1");

        Assert.Equal((said, ""), (refused.Status, await world.ReadDraftsAsync(Raised)));
        Assert.NotEmpty(world.Log.Lines);
        Assert.DoesNotContain(world.Log.Lines, line => line.Contains("zqxbeta", StringComparison.Ordinal));
    }

    // Consulting the glossary opens no text; asking for the list opens the text of each item of the person in the block, and raising the doubt opens the one of its item again.
    [DatabaseFact]
    public async Task ListOfWordsIsAReadingOfEachItemOfTheBlock()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Texts);

        var consulted = await world.GlossaryScreenAsync(items[0]);
        var afterConsulted = await world.ReadDraftsAsync(Readings);
        var listed = await world.GlossaryScreenAsync(items[0], Fields(consulted, DoubtWords.OpenAct));
        var afterListed = await world.ReadDraftsAsync(Readings);
        _ = await RaiseAsync(world, items[0], listed, $"{items[1]}:0");

        Assert.Equal(("", $"{items[0]},{items[1]}"), (afterConsulted, afterListed));
        Assert.Equal($"{items[0]},{items[1]},{items[1]}", await world.ReadDraftsAsync(Readings));
    }

    [DatabaseFact]
    public async Task DoubtSentAgainIsRaisedOnceAndOpensNoText()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Texts);
        var listed = await ListedAsync(world, items[0]);

        var first = await RaiseAsync(world, items[0], listed, $"{items[0]}:0");
        var again = await RaiseAsync(world, items[0], listed, $"{items[0]}:0");

        Assert.Equal((HttpStatusCode.SeeOther, HttpStatusCode.Conflict), (first.Status, again.Status));
        Assert.Contains(DoubtWords.RepeatedNote, again.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("zqxalfa", again.Page, StringComparison.Ordinal);
        Assert.Single(Assert.Single(await OpenAsync(world)).Records);
    }

    [DatabaseTheory]
    [InlineData("")]
    [InlineData("{0}")]
    [InlineData("{0}:2")]
    [InlineData("{0}:-1")]
    [InlineData("{0}:0:0")]
    [InlineData("999999:0")]
    public async Task ChoiceOutOfTheListRaisesNothingAndGivesTheListBack(string choice)
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Texts);

        var refused = await RaiseAsync(world, items[0], await ListedAsync(world, items[0]), choice.Replace("{0}", items[0].ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal));

        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Contains(choice.Length == 0 ? DoubtWords.NothingChosen : DoubtWords.Outdated, refused.Page, StringComparison.Ordinal);
        Assert.Equal(3, Choices().Count(refused.Page));
        Assert.Equal("", await world.ReadDraftsAsync(Raised));
    }

    [DatabaseFact]
    public async Task OnlyWhoHasTheItemToAnnotateRaisesADoubt()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Texts);
        var curator = await world.SecondPersonAsync("Curadoria do acervo");
        var fields = Chosen(await ListedAsync(world, items[0]), $"{items[0]}:0");

        var curating = await world.GlossaryScreenAsync(items[0], fields, curator);
        world.Key.Before(() => world.RemoveAssignmentAsync(items[0]));
        var takenMeanwhile = await world.GlossaryScreenAsync(items[0], fields);
        var taken = await world.GlossaryScreenAsync(items[0], fields);

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.NotFound), (curating.Status, takenMeanwhile.Status, taken.Status));
        Assert.Equal("", await world.ReadDraftsAsync(Raised));
    }

    // The word is of no place of the text, so the list would come back, of a block with nothing of the person left.
    [DatabaseFact]
    public async Task WhoLosesTheOnlyItemOfTheBlockWhileTheListOpensGetsAnAddressThatDoesNotExist()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", ["zqxalfa zqxbeta"]);
        var listed = await ListedAsync(world, items[0]);
        BeforeTheKey(world, 2, () => world.RemoveAssignmentAsync(items[0]));

        var lost = await RaiseAsync(world, items[0], listed, $"{items[0]}:9");

        Assert.Equal(HttpStatusCode.NotFound, lost.Status);
        Assert.Equal("", await world.ReadDraftsAsync(Raised));
    }

    // The conversation is read whole by who has one item of it, and only the words of the items of the person are theirs to doubt.
    [DatabaseFact]
    public async Task ItemOfAnotherIsNeverOfferedToADoubt()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Texts);
        await world.RemoveAssignmentAsync(items[1]);
        var listed = await ListedAsync(world, items[0]);
        var opened = await world.ReadDraftsAsync(Readings);

        var forged = await RaiseAsync(world, items[0], listed, $"{items[1]}:0");
        var afterForged = await world.ReadDraftsAsync(Raised);
        var raised = await RaiseAsync(world, items[0], forged, $"{items[0]}:1");

        Assert.Contains("zqxbeta", listed.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("zqxgama", listed.Page, StringComparison.Ordinal);
        Assert.Equal($"{items[0]}", opened);
        Assert.Equal((HttpStatusCode.BadRequest, "", HttpStatusCode.SeeOther), (forged.Status, afterForged, raised.Status));
        Assert.Equal("zqxbeta", Assert.Single(await OpenAsync(world)).Term);
    }

    // The item is opened under whatever grant is in force by then, so who has another function reads it, and the reading stays in the chain though the doubt is refused.
    [DatabaseTheory]
    [InlineData(1, null, false)]
    [InlineData(1, "Curadoria do acervo", true)]
    [InlineData(2, null, false)]
    [InlineData(2, "Curadoria do acervo", true)]
    [InlineData(3, null, true)]
    [InlineData(3, "Curadoria do acervo", true)]
    public async Task WhoLeavesTheAnnotationWhileTheDoubtIsSentIsToldSoAndRaisesNothing(int keyRead, string? nowHolds, bool opensTheItem)
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", Texts);
        var listed = await ListedAsync(world, items[0]);
        var left = false;
        BeforeTheKey(world, keyRead, async () =>
        {
            await SeededGrants.ChangeAsync(world.Submissions.Database, SubmissionWorld.Person, SubmissionWorld.NameOf(SubmissionWorld.Domain), nowHolds);
            left = true;
        });

        var refused = await RaiseAsync(world, items[0], listed, $"{items[0]}:1");

        Assert.True(left);
        Assert.Equal(HttpStatusCode.Forbidden, refused.Status);
        Assert.Contains(DoubtWords.FunctionLost, refused.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("zqxbeta", refused.Page, StringComparison.Ordinal);
        Assert.Equal("", await world.ReadDraftsAsync(Raised));
        Assert.Equal($"{items[0]},{items[1]}{(opensTheItem ? $",{items[0]}" : "")}", await world.ReadDraftsAsync(Readings));
    }

    // The address of the glossary says no block, so the list is of the one last opened under the form, and not of the one the item is in.
    [DatabaseFact]
    public async Task ListIsOfTheBlockLastOpened()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", [.. Enumerable.Range(0, MaterialBlocks.Size + 1).Select(part => $"zqxparte{part.ToString(CultureInfo.InvariantCulture)}")]);
        var closed = await world.ScreenAsync(items[0], leaving: Token);
        var second = await world.ScreenAsync(items[0], [.. Fields(closed, string.Empty).Where(field => field.Key != MaterialText.BlockKey), new(MaterialText.BlockKey, "2")], leaving: Token);

        var consulted = await world.GlossaryAsync(items[0], $"{MaterialText.OpeningKey}={OpeningOf(second)}");

        Assert.Equal(HttpStatusCode.OK, second.Status);
        Assert.Matches("<form id=\"duvida-abrir\"[^~]*?name=\"bloco\" value=\"2\"", consulted);
    }

    /// <summary>Acts right before the reading of the key given: the glossary makes the first, the opening of the item the second and the recording the third.</summary>
    private static void BeforeTheKey(MarkingWorld world, int reading, Func<Task> act) => world.Key.Before(reading == 1 ? act : () =>
    {
        BeforeTheKey(world, reading - 1, act);
        return Task.CompletedTask;
    });

    private static async Task<IReadOnlyList<GlossaryDoubt>> OpenAsync(MarkingWorld world)
    {
        var curator = ContentActor.Person(await world.SecondPersonAsync("Curadoria do acervo"));
        var open = await new GlossaryDoubts(world.Submissions.DataSource, world.Submissions.Content, TimeProvider.System).ReadOpenAsync(curator, 1, Token);
        Assert.NotNull(open);
        return open;
    }

    private static async Task<Reply> ListedAsync(MarkingWorld world, long item)
    {
        var listed = await world.GlossaryScreenAsync(item, Fields(await world.GlossaryScreenAsync(item), DoubtWords.OpenAct));
        Assert.Equal(HttpStatusCode.OK, listed.Status);
        return listed;
    }

    private static Task<Reply> RaiseAsync(MarkingWorld world, long item, Reply from, string choice) => world.GlossaryScreenAsync(item, Chosen(from, choice));

    private static List<KeyValuePair<string, string>> Chosen(Reply from, string choice) => [.. Fields(from, DoubtWords.RaiseAct), new(DoubtWords.WordField, choice)];

    /// <summary>What every form of the region posts: the opening of the form beside it, the first block, the readings the page saw and the act of its button.</summary>
    private static List<KeyValuePair<string, string>> Fields(Reply page, string act) =>
        [new(MaterialText.OpeningKey, OpeningOf(page)), new(MaterialText.BlockKey, "1"), new(MaterialText.SeenKey, Seen().Match(page.Page).Groups[1].Value), new(MaterialText.ActKey, act)];

    private static string OpeningOf(Reply page) => Opening().Match(page.Page).Groups[1].Value;

    [GeneratedRegex("name=\"abertura\" value=\"([0-9a-f]{64})\"")]
    private static partial Regex Opening();

    [GeneratedRegex("name=\"leituras\" value=\"([0-9]+)\"")]
    private static partial Regex Seen();

    [GeneratedRegex("<form id=\"duvida-formulario\".*?</form>", RegexOptions.Singleline)]
    private static partial Regex DoubtForm();

    [GeneratedRegex("<option value=\"([0-9]+:[0-9]+)\"")]
    private static partial Regex Choices();
}
