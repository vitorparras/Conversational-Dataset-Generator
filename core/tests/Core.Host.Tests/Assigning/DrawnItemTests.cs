using System.Net;
using System.Text.RegularExpressions;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Tests.Annotation;
using Core.Host.Tests.Submissions;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests.Assigning;

/// <summary>
/// What the draw lets a person see and mark: an item two people have answers byte for byte as one only the person has, a conversation opens to who has one item of it, and the other items
/// of the conversation are read there and never marked. An item that came back answers byte for byte as one never seen.
/// </summary>
[Trait("Category", "Database")]
public sealed partial class DrawnItemTests
{
    private const string Annotations = "SELECT count(*)::text FROM content.annotation";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task DrawnAndUndrawnItemAnswerTheSameBytes()
    {
        await using var drawn = await MarkingWorld.CreateAsync();
        await using var undrawn = await MarkingWorld.CreateAsync();
        var (other, removed) = (await drawn.SecondPersonAsync(), await undrawn.SecondPersonAsync());
        await RemoveAsync(undrawn, undrawn.Item, removed, by: await undrawn.SecondPersonAsync("Curadoria do acervo"));
        _ = await SeededAnnotations.RecordAsync(drawn.Submissions.DataSource, SubmissionWorld.Domain, other, drawn.Item);

        var (ofTheDrawn, ofTheUndrawn) = (await AnswersAsync(drawn), await AnswersAsync(undrawn));

        Assert.Equal(ofTheUndrawn, ofTheDrawn);
        Assert.Equal(("2", "1"), (Assert.Single(await drawn.ReadAsync(Annotations)), Assert.Single(await undrawn.ReadAsync(Annotations))));
    }

    [DatabaseFact]
    public async Task ItemThatCameBackLooksLikeANewOne()
    {
        await using var returned = await MarkingWorld.CreateAsync();
        await using var unseen = await MarkingWorld.CreateAsync();
        var first = Marked(await returned.ScreenAsync(returned.Item, [new(MaterialText.SeenKey, "0")], leaving: Token), "zqx-cat-b");
        _ = await returned.KeepDraftAsync(returned.Item, first);
        _ = await returned.ScreenAsync(returned.Item, first, leaving: Token);
        await returned.ReturnAsync(returned.Item);
        var previous = Assert.Single(await returned.ReadAsync("SELECT id::text FROM content.annotation"));
        var (beside, besideUnseen) = ((await returned.MaterialAsync("comment", parts: 2)).Items, (await unseen.MaterialAsync("comment", parts: 2)).Items);

        var (ofTheReturned, ofTheUnseen) = (await CorrectingAsync(returned, previous), await CorrectingAsync(unseen, previous));
        var (seenAgain, seenFirst) = (await AnswersAsync(returned), await AnswersAsync(unseen));

        Assert.Equal((HttpStatusCode.NotFound, ofTheUnseen), (ofTheReturned.Status, ofTheReturned));
        Assert.Equal(seenFirst, seenAgain);
        Assert.Equal(besideUnseen, beside);
        Assert.All([returned.Item, .. beside], item => Assert.Contains($"\"{ScreenPaths.MarkingItemOf(item)}\"", seenAgain[0], StringComparison.Ordinal));
        Assert.Equal(["zqx-cat-b", "zqx-cat-a"], await returned.ReadAsync("SELECT categories FROM content.annotation ORDER BY id"));
    }

    [DatabaseFact]
    public async Task ConversationOpensToWhoHasOneItemOfIt()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", 3);
        await RemoveAsync(world, items[1], SubmissionWorld.Person);
        await RemoveAsync(world, items[2], SubmissionWorld.Person);

        var opened = await world.ScreenAsync(items[0], [new(MaterialText.SeenKey, "0")], leaving: Token);

        Assert.Equal(HttpStatusCode.OK, opened.Status);
        Assert.All(["zqx-parte-1", "zqx-parte-2", "zqx-parte-3"], text => Assert.Contains(text, opened.Page, StringComparison.Ordinal));
    }

    [DatabaseFact]
    public async Task ItemOfAnotherIsNeverMarked()
    {
        await using var world = await MarkingWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("conversation", 2);
        await RemoveAsync(world, items[1], SubmissionWorld.Person);
        var (label, mine) = (world.Taxonomy.Label(world.Taxonomy.First), await world.ScreenAsync(items[0], leaving: Token));
        var (_, form) = await world.OpenAsync(items[0]);
        var load = form.GetProperty("load").GetString();

        var (page, missing) = (await world.ScreenAsync(items[1], leaving: Token), await world.ScreenAsync(999_999, leaving: Token));
        var posted = await world.ScreenAsync(items[1], Marked(mine), leaving: Token);
        var (opening, _) = await world.OpenAsync(items[1]);
        var (recording, _) = await world.PostWithAsync(items[1], label, load);

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (missing.Status, page.Status));
        Assert.Equal(Without(missing.Page, 999_999), Without(page.Page, items[1]));
        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.NotFound), (posted.Status, opening, recording));
        Assert.Equal("0", Assert.Single(await world.ReadAsync(Annotations)));
    }

    // What the route of the program answers to who says the annotation given is corrected.
    private static async Task<(HttpStatusCode Status, string? Detail)> CorrectingAsync(MarkingWorld world, string annotation)
    {
        var (_, form) = await world.OpenAsync(world.Item);
        var label = world.Taxonomy.Label(world.Taxonomy.First);
        var (status, said) = await world.PostWithAsync(world.Item, $"{label[..^1]},\"corrects\":{annotation}}}", form.GetProperty("load").GetString());
        return (status, said.GetProperty("detail").GetString());
    }

    // Every answer the person gets about the item, from the list to the annotation recorded, with the tokens drawn for each opening and the moment the criteria were asked taken out.
    private static async Task<string[]> AnswersAsync(MarkingWorld world)
    {
        var list = await world.ListAsync();
        var page = await world.ScreenAsync(world.Item, leaving: Token);
        var block = await world.ScreenAsync(world.Item, [new(MaterialText.SeenKey, "0")], leaving: Token);
        var (status, form) = await world.OpenAsync(world.Item);
        var (criteria, glossary) = (await world.CriteriaAsync(world.Item, string.Empty), await world.GlossaryAsync(world.Item, string.Empty));
        var recorded = await world.ScreenAsync(world.Item, Marked(page), leaving: Token);
        var after = await world.ScreenAsync(world.Item, leaving: Token);
        return
        [
            .. new[]
            {
                $"{list.Status} {list.Page}", $"{page.Status} {page.Page}", $"{block.Status} {block.Page}", $"{status} {form.GetRawText()}", criteria, glossary, $"{recorded.Status} {recorded.Location} {recorded.Page}",
                $"{after.Status} {after.Page}",
            }.Select(answer => Drawn().Replace(answer, "zqx")),
        ];
    }

    private static List<KeyValuePair<string, string>> Marked(Reply page, string category = "zqx-cat-a") =>
    [
        new(MarkingForm.OpeningField, Assert.Single(Opening().Matches(page.Page)).Groups[1].Value),
        new(MaterialText.ActKey, MarkingForm.RecordAct),
        new(MarkingForm.ChoiceField, category),
        new(MarkingForm.PrincipalField, category),
        new(MarkingForm.AxisFieldOf("zqx-eixo"), "alto"),
    ];

    private static async Task RemoveAsync(MarkingWorld world, long item, long person, long by = SubmissionWorld.Person) =>
        Assert.NotEqual(0, await SeededAssignments.TakeAsync(world.Submissions.DataSource, SubmissionWorld.Domain, by, person, item));

    private static string Without(string page, long item) => page.Replace(ScreenPaths.MarkingItemOf(item), "/zqx", StringComparison.Ordinal);

    [GeneratedRegex("name=\"abertura\" value=\"([0-9a-f]{64})\"", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Opening();

    [GeneratedRegex("[0-9a-f]{64}|(?<=Em vigor em\\s*)<time [^>]*>[^<]*</time>", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Drawn();
}
