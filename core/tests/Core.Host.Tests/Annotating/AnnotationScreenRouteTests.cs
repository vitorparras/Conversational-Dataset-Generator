using System.Net;
using System.Text.RegularExpressions;
using Core.Host.Endpoints;
using Core.Persistence.Content.Writing;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests.Annotating;

/// <summary>
/// The screen that reads an item to annotate (issue 126) behind the real gates, the real route and the desk the root registers: only the annotation of the domain reaches it, any other
/// function and any item out of the stock answer as an address that does not exist and read nothing, each form shows its structure, and every item the block or the search opens is
/// one reading in the chain.
/// </summary>
[Trait("Category", "Database")]
public sealed partial class AnnotationScreenRouteTests
{
    private const string Missing = "/zqx-nao-existe-6121";

    private const string Readings = "SELECT count(*)::text FROM public.custody_event WHERE step = 'pseudonymized_text_read'";

    private const string ItemsRead = "SELECT count(DISTINCT item_id)::text FROM public.custody_event WHERE step = 'pseudonymized_text_read'";

    private const string Refusals =
        "SELECT coalesce(string_agg(concat_ws('|', actor_person_id, item_kind, item_id, reason, reference), ',' ORDER BY sequence), '') FROM public.custody_event WHERE step = 'access_refused'";

    private static readonly DateTimeOffset Eight = new(2031, 3, 4, 8, 0, 0, TimeSpan.Zero);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task OnlyAnnotationOfTheDomainReachesTheItem()
    {
        await using var world = await ReversalScreensWorld.StartAsync(refusals: true);
        var author = ItemTexts.Marker();
        var items = await world.MaterialAsync("conversation", ($"zqx {author} abre", Said(0, author)));
        var outOfTheStock = await world.ItemOfAnOpenBatchAsync();

        var reached = await world.GetAsync(ScreenPaths.AnnotationItemOf(items[0]), ReversalScreensWorld.Annotator);
        var readings = await world.ScalarAsync(Readings);
        var notAccepted = await world.GetAsync(ScreenPaths.AnnotationItemOf(outOfTheStock), ReversalScreensWorld.Annotator);
        var missing = await world.GetAsync(Missing, ReversalScreensWorld.Annotator);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.NotFound), (reached.Status, notAccepted.Status));
        Assert.Contains("<h1>Anotar</h1>", reached.Page, StringComparison.Ordinal);
        Assert.Contains($"zqx {author} abre", reached.Page, StringComparison.Ordinal);
        Assert.Equal(WithoutAddress(missing.Page), WithoutAddress(notAccepted.Page));
        Assert.Equal(("1", "1"), (readings, await world.ScalarAsync(Readings)));
        Assert.Equal(
            $"{ReversalScreensWorld.Annotator}|person|{ReversalScreensWorld.Annotator}|route_not_reached|anotar/itens/id", await world.ScalarAsync(Refusals));
    }

    [DatabaseFact]
    public async Task OtherFunctionsGetAnAddressThatDoesNotExist()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var items = await world.MaterialAsync("document", ("zqx secao unica", new ItemStructure(0)));

        var curating = await world.GetAsync(ScreenPaths.AnnotationItemOf(items[0]));
        var missing = await world.GetAsync(Missing);

        Assert.Equal(HttpStatusCode.NotFound, curating.Status);
        Assert.Equal(WithoutAddress(missing.Page), WithoutAddress(curating.Page));
        Assert.DoesNotContain("zqx secao unica", curating.Page, StringComparison.Ordinal);
        Assert.Equal("0", await world.ScalarAsync(Readings));
    }

    [DatabaseFact]
    public async Task EachFormShowsItsStructure()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var (first, second) = (ItemTexts.Marker(), ItemTexts.Marker());
        var conversation = await world.MaterialAsync("conversation", ("zqx primeira", Said(0, first)), ("zqx resposta", Said(1, second) with { RepliesTo = 0 }));
        var comment = await world.MaterialAsync("comment", ("zqx comentario", new ItemStructure(0, SaidAt: Eight)));
        var document = await world.MaterialAsync("document", ("zqx secao um", new ItemStructure(0)), ("zqx secao dois", new ItemStructure(1)));
        var sequence = await world.MaterialAsync("labeled_sequence", ("zqx trecho um", new ItemStructure(0)), ("zqx trecho dois", new ItemStructure(1)));
        var before = await world.MaterialAsync("document", ("zqx sem estrutura", null));

        var talk = (await world.GetAsync(ScreenPaths.AnnotationItemOf(conversation[1]), ReversalScreensWorld.Annotator)).Page;
        var said = (await world.GetAsync(ScreenPaths.AnnotationItemOf(comment[0]), ReversalScreensWorld.Annotator)).Page;
        var sections = (await world.GetAsync(ScreenPaths.AnnotationItemOf(document[0]), ReversalScreensWorld.Annotator)).Page;
        var passages = (await world.GetAsync(ScreenPaths.AnnotationItemOf(sequence[1]), ReversalScreensWorld.Annotator)).Page;
        var undeclared = (await world.GetAsync(ScreenPaths.AnnotationItemOf(before[0]), ReversalScreensWorld.Annotator)).Page;

        Assert.Contains(first, talk, StringComparison.Ordinal);
        Assert.Contains($"{second}, em resposta à mensagem 1", talk, StringComparison.Ordinal);
        Assert.Contains("datetime=\"2031-03-04T08:01:00.0000000+00:00\"", talk, StringComparison.Ordinal);
        Assert.DoesNotContain(ReversalScreensWorld.Original, talk, StringComparison.Ordinal);
        Assert.Contains("Comentário, autoria não declarada", said, StringComparison.Ordinal);
        Assert.Contains("datetime=\"2031-03-04T08:00:00.0000000+00:00\"", said, StringComparison.Ordinal);
        Assert.Contains("Seção 1 de 2", sections, StringComparison.Ordinal);
        Assert.Contains("Seção 2 de 2", sections, StringComparison.Ordinal);
        Assert.Contains("Trecho 2 de 2", passages, StringComparison.Ordinal);
        Assert.Contains("<blockquote class=\"sample__text\">zqx trecho dois</blockquote>", passages, StringComparison.Ordinal);
        Assert.Contains("Estrutura não declarada", undeclared, StringComparison.Ordinal);
        Assert.Contains("zqx sem estrutura", undeclared, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task SearchRecordsEachItemOpened()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var author = ItemTexts.Marker();
        var items = await world.MaterialAsync(
            "conversation",
            [.. Enumerable.Range(0, 6).Select(at => (at is 1 or 5 ? $"zqx mensagem {at} com zqxachado" : $"zqx mensagem {at}", Said(at, author)))]);

        var block = await world.GetAsync(ScreenPaths.AnnotationItemOf(items[0]), ReversalScreensWorld.Annotator);
        var ofTheBlock = await world.ScalarAsync(Readings);
        var search = await world.GetAsync($"{ScreenPaths.AnnotationItemOf(items[0])}?busca=zqxachado", ReversalScreensWorld.Annotator);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (block.Status, search.Status));
        Assert.Equal(("4", "10", "6"), (ofTheBlock, await world.ScalarAsync(Readings), await world.ScalarAsync(ItemsRead)));
        Assert.Contains("2 ocorrências de “zqxachado”: 1 neste bloco, 1 no bloco 2.", search.Page, StringComparison.Ordinal);
        Assert.Contains("<mark>zqxachado</mark>", search.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("zqx mensagem 5", search.Page, StringComparison.Ordinal);
    }

    private static ItemStructure Said(int position, string author) => new(position, SaidAt: Eight.AddMinutes(position), AuthorMarker: author);

    private static string WithoutAddress(string page) => AddressOfTheSelector().Replace(page, string.Empty);

    [GeneratedRegex("action=\"[^\"]*\"", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex AddressOfTheSelector();
}
