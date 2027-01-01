using System.Globalization;
using System.Net;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Tests.Submissions;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests.Arbitrating;

/// <summary>
/// The queue of the divergences and the page of one, behind the real gate over a database of its own: who arbitrates sees what waits and how long, the two readings beside the text and
/// nothing of whose they are, and decides once; whoever annotated the item does not reach it.
/// </summary>
[Trait("Category", "Database")]
public sealed class DivergenceScreensRouteTests
{
    private const string FirstReason = "contexto-insuficiente";
    private const string CaptionOfTheReason = "Motivo ZQX do contexto";

    private static string Reason => DivergenceTexts.ReasonPrefix + FirstReason;

    private static string ProofIn(Reply decided) => Assert.IsType<string>(decided.Location)[ScreenPaths.Divergences.Length..];

    [DatabaseFact]
    public async Task PageOfTheArbitrationNamesNobody()
    {
        await using var world = await DivergenceWorld.CreateAsync();
        await world.NumberAnnotationsFromAsync(734_002_100);
        var (item, divergence) = await world.DivergeAsync();
        var annotations = await world.Marking.ReadAsync("SELECT id::text FROM content.annotation ORDER BY id");

        var closed = await world.PageAsync(divergence);
        var opened = await world.OpenAsync(divergence);

        Assert.Equal(["734002100", "734002101"], annotations);
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (closed.Status, opened.Status));
        Assert.DoesNotContain(DivergenceWorld.Words, closed.Page, StringComparison.Ordinal);
        Assert.All([closed.Page, opened.Page], page =>
        {
            var main = MainOf(page);
            Assert.Equal($"Item {item}", main.QuerySelector("h1")?.TextContent);
            Assert.Equal(["Leitura 1", "Leitura 2"], main.QuerySelectorAll(".leitura > h2").Select(head => head.TextContent));
            Assert.DoesNotContain("zqx-active", main.OuterHtml, StringComparison.Ordinal);
            Assert.Null(main.QuerySelector("time"));
            Assert.DoesNotContain("ZQX-", page, StringComparison.Ordinal);
            Assert.All(annotations, annotation => Assert.DoesNotContain(annotation, page, StringComparison.Ordinal));
        });
        Assert.Equal(["zqx-um", "zqx-dois"], MainOf(opened.Page).QuerySelectorAll("mark").Select(mark => mark.TextContent));
        Assert.Equal(
            [("Categoria ZQX A", "zqx-um"), ("Categoria ZQX B", "zqx-dois")],
            Readings(opened.Page).Select(reading => (reading["Categorias"], reading["Apoio"])).Order());
    }

    [DatabaseFact]
    public async Task ItemIAnnotatedIsNotInMyQueue()
    {
        await using var world = await DivergenceWorld.CreateAsync();
        var third = await world.Marking.SecondPersonAsync();
        var (_, mine) = await world.DivergeAsync();
        var (notMine, _) = await world.DivergeAsync(first: third);
        await SeededGrants.ChangeAsync(
            world.Marking.Submissions.Database, DivergenceWorld.First, SubmissionWorld.NameOf(SubmissionWorld.Domain), PersonFunctions.Arbitration);

        var ofTheAuthor = await world.ListAsync(DivergenceWorld.First);
        var ofAnother = await world.ListAsync();
        var page = await world.PageAsync(mine, DivergenceWorld.First);
        var decided = await world.DecideAsync(mine, DivergenceTexts.First, "outro", DivergenceWorld.First);
        var missing = await world.PageAsync(long.MaxValue, DivergenceWorld.First);

        Assert.Equal([$"Item {notMine}"], Rows(ofTheAuthor.Page).Select(row => row[0]));
        Assert.Equal(2, Rows(ofAnother.Page).Length);
        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.NotFound), (page.Status, decided.Status, missing.Status));
        Assert.Equal(missing.Page.Replace(Text(long.MaxValue), Text(mine), StringComparison.Ordinal), page.Page);
        Assert.Equal(["0"], await world.Marking.ReadAsync("SELECT count(*)::text FROM content.resolution"));
    }

    [DatabaseFact]
    public async Task UndecidableIsCountedWithItsReason()
    {
        await using var world = await DivergenceWorld.CreateAsync();
        var (_, divergence) = await world.DivergeAsync();

        var decided = await world.DecideAsync(divergence, DivergenceTexts.Neither, Reason);
        var list = await world.ListAsync(query: ProofIn(decided));

        Assert.Equal(HttpStatusCode.SeeOther, decided.Status);
        Assert.Contains(DivergencesScreen.RecordedNote, list.Page, StringComparison.Ordinal);
        Assert.Contains(DivergencesScreen.Nothing, list.Page, StringComparison.Ordinal);
        Assert.Equal([("Campanha 1", $"{CaptionOfTheReason}: 1")], Facts(Assert.Single(MainOf(list.Page).QuerySelectorAll("#nao-decidiveis"))).Select(fact => (fact.Key, fact.Value)));
        Assert.Equal(
            [$"nothing,taxonomy_reason,{FirstReason}"],
            await world.Marking.ReadAsync("SELECT coalesce(chosen_annotation_id::text, 'nothing') || ',' || motive || ',' || undecided_reason FROM content.resolution"));
        Assert.Equal(["2"], await world.Marking.ReadAsync("SELECT count(*)::text FROM content.annotation"));
    }

    [DatabaseFact]
    public async Task DecisionRecordedIsToldOnlyToWhoRecordedIt()
    {
        await using var world = await DivergenceWorld.CreateAsync();
        var (_, divergence) = await world.DivergeAsync();
        await SeededGrants.ChangeAsync(
            world.Marking.Submissions.Database, DivergenceWorld.First, SubmissionWorld.NameOf(SubmissionWorld.Domain), PersonFunctions.Arbitration);
        var proof = ProofIn(await world.DecideAsync(divergence, DivergenceTexts.Neither, Reason));

        var typed = await world.ListAsync(query: $"?{DivergenceScreensEndpoint.RecordedMark}");
        var forged = await world.ListAsync(query: $"?{DivergenceScreensEndpoint.RecordedMark}=zqx-forjada");
        var ofAnother = await world.ListAsync(DivergenceWorld.First, proof);

        Assert.All([typed, forged, ofAnother], list =>
        {
            Assert.Equal(HttpStatusCode.OK, list.Status);
            Assert.DoesNotContain(DivergencesScreen.RecordedNote, list.Page, StringComparison.Ordinal);
        });
    }

    [DatabaseFact]
    public async Task QueueTellsSizeAndAge()
    {
        await using var world = await DivergenceWorld.CreateAsync();
        var (younger, first) = await world.DivergeAsync();
        var (older, second) = await world.DivergeAsync();
        await world.AgeAsync(first, 2);
        await world.AgeAsync(second, 9);

        var list = await world.ListAsync();

        Assert.Equal("2 abertas, a mais antiga há 9 dias", ScreenPattern.StatusOf(list.Page));
        Assert.Equal([[$"Item {older}", "Categorias, Principal", "9 dias"], [$"Item {younger}", "Categorias, Principal", "2 dias"]], Rows(list.Page));
    }

    [DatabaseFact]
    public async Task StaleSupportIsShownAsSuch()
    {
        await using var world = await DivergenceWorld.CreateAsync();
        var (_, divergence) = await world.DivergeAsync();
        await world.StaleAsync(DivergenceWorld.SecondWord.Start);

        var opened = await world.OpenAsync(divergence);

        Assert.Equal(["zqx-um"], MainOf(opened.Page).QuerySelectorAll("mark").Select(mark => mark.TextContent));
        Assert.Equal(["zqx-um", DivergenceScreen.Stale], Readings(opened.Page).OrderBy(reading => reading["Categorias"]).Select(reading => reading["Apoio"]));
    }

    [DatabaseFact]
    public async Task WithoutTheGrantTheQueueIsEmpty()
    {
        await using var world = await DivergenceWorld.CreateAsync();
        var (_, divergence) = await world.DivergeAsync();
        await SeededGrants.RevokeAsync(world.Marking.Submissions.Database, world.Arbiter, SubmissionWorld.NameOf(SubmissionWorld.Domain));

        var list = await world.ListAsync();
        var page = await world.PageAsync(divergence);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.NotFound), (list.Status, page.Status));
        Assert.Contains("Você não tem concessão em nenhum domínio.", list.Page, StringComparison.Ordinal);
        Assert.Empty(Rows(list.Page));
    }

    [DatabaseFact]
    public async Task OnlyArbitrationReachesTheDivergences()
    {
        await using var world = await DivergenceWorld.CreateAsync();
        var (_, divergence) = await world.DivergeAsync();

        var list = await world.ListAsync(DivergenceWorld.First);
        var page = await world.PageAsync(divergence, DivergenceWorld.First);

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (list.Status, page.Status));
    }

    [DatabaseFact]
    public async Task ReadingChosenIsRecordedOnceAndTheSecondDecisionIsTold()
    {
        await using var world = await DivergenceWorld.CreateAsync();
        var (_, divergence) = await world.DivergeAsync();

        var decided = await world.DecideAsync(divergence, DivergenceTexts.Second, "ambigua");
        var again = await world.DecideAsync(divergence, DivergenceTexts.First, "outro");
        var visited = await world.PageAsync(divergence);

        Assert.Equal((HttpStatusCode.SeeOther, HttpStatusCode.Conflict, HttpStatusCode.OK), (decided.Status, again.Status, visited.Status));
        Assert.Contains(DivergenceScreen.DecidedMeanwhile, again.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("utra pessoa", again.Page, StringComparison.Ordinal);
        Assert.Contains(DivergenceScreen.AlreadyDecided, visited.Page, StringComparison.Ordinal);
        Assert.Equal(["definition_ambiguous"], await world.Marking.ReadAsync("SELECT motive FROM content.resolution WHERE chosen_annotation_id IS NOT NULL"));
    }

    [DatabaseFact]
    public async Task DecisionTheChainRefusesIsToldAndRecordsNothing()
    {
        await using var world = await DivergenceWorld.CreateAsync();
        var (_, divergence) = await world.DivergeAsync();
        await world.Marking.RefuseInTheChainAsync("divergence_resolved");

        var refused = await world.DecideAsync(divergence, DivergenceTexts.First, "outro");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, refused.Status);
        Assert.Contains("A decisão não foi gravada", refused.Page, StringComparison.Ordinal);
        Assert.NotNull(MainOf(refused.Page).QuerySelector($"input[name='{DivergenceScreen.DecisionField}'][value='{DivergenceTexts.First}'][checked]"));
        Assert.Equal(["0"], await world.Marking.ReadAsync("SELECT count(*)::text FROM content.resolution"));
    }

    [DatabaseFact]
    public async Task DecisionThatLacksAFieldComesBackAndRecordsNothing()
    {
        await using var world = await DivergenceWorld.CreateAsync();
        var (_, divergence) = await world.DivergeAsync();

        var refused = await world.DecideAsync(divergence, DivergenceTexts.First, Reason);

        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Contains(DivergenceScreen.MotiveOfTheOther, refused.Page, StringComparison.Ordinal);
        Assert.NotNull(MainOf(refused.Page).QuerySelector($"input[name='{DivergenceScreen.DecisionField}'][value='{DivergenceTexts.First}'][checked]"));
        Assert.Null(MainOf(refused.Page).QuerySelector(".sample__text"));
        Assert.Equal(["0"], await world.Marking.ReadAsync("SELECT count(*)::text FROM content.resolution"));
    }

    [DatabaseFact]
    public async Task EachTextOpenedIsAReadingAndThePostSentAgainReadsNothing()
    {
        await using var world = await DivergenceWorld.CreateAsync();
        var (_, divergence) = await world.DivergeAsync();
        var reads = $"SELECT count(*)::text FROM public.custody_event WHERE step = 'pseudonymized_text_read' AND actor_person_id = {world.Arbiter}";

        _ = await world.PageAsync(divergence);
        var before = Assert.Single(await world.Marking.ReadAsync(reads));
        var opened = await world.OpenAsync(divergence);
        var after = Assert.Single(await world.Marking.ReadAsync(reads));
        var again = await world.OpenAsync(divergence);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.Conflict), (opened.Status, again.Status));
        Assert.Contains(DivergenceScreen.ReadDone, opened.Page, StringComparison.Ordinal);
        Assert.Contains(MaterialText.RepeatedNote, again.Page, StringComparison.Ordinal);
        Assert.DoesNotContain(DivergenceWorld.Words, again.Page, StringComparison.Ordinal);
        Assert.Equal(("0", "1", "1"), (before, after, Assert.Single(await world.Marking.ReadAsync(reads))));
    }

    [DatabaseFact]
    public async Task WhoLosesTheGrantBeforeTheCountIsRefusedAndNotToldThePageWasSentAgain()
    {
        await using var world = await DivergenceWorld.CreateAsync();
        var (_, divergence) = await world.DivergeAsync();
        var opened = await world.OpenAsync(divergence);
        var submissions = world.Marking.Submissions;

        var refused = await SubmissionContention.BeforeTheCountAsync(
            submissions,
            () => world.OpenAsync(divergence, seen: 1),
            () => SeededGrants.RevokeAsync(submissions.Database, world.Arbiter, SubmissionWorld.NameOf(SubmissionWorld.Domain)));

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.Forbidden), (opened.Status, refused.Status));
        Assert.Contains(WithoutGrantScreen.Explained, refused.Page, StringComparison.Ordinal);
    }

    private static string Text(long number) => number.ToString(CultureInfo.InvariantCulture);

    private static IElement MainOf(string page) => Assert.Single(new HtmlParser().ParseDocument(page).QuerySelectorAll("main"));

    private static string[][] Rows(string page) => ScreenPattern.RowsOf(MainOf(page));

    private static Dictionary<string, string>[] Readings(string page) => [.. MainOf(page).QuerySelectorAll(".leitura").Select(Facts)];

    private static Dictionary<string, string> Facts(IElement within) =>
        within.QuerySelectorAll(".facts__item").ToDictionary(fact => fact.QuerySelector("dt")!.TextContent.Trim(), fact => fact.QuerySelector("dd")!.TextContent.Trim());
}
