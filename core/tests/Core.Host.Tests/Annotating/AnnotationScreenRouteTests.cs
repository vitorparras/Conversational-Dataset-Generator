using System.Net;
using System.Text.RegularExpressions;
using Core.Host.Endpoints;
using Core.Persistence.Content.Writing;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests.Annotating;

/// <summary>
/// The screen that reads an item to annotate (issue 126) behind the real gates, the real route and the desk the root registers: only the annotation of the domain reaches it, any other
/// function and any item out of the stock answer as an address that does not exist and read nothing, each form shows its structure, the address reads nothing, every item a posted
/// block or search opens is one reading in the chain, and a post sent again reads nothing.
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

        var reached = await world.GetAsync(ScreenPaths.MarkingItemOf(items[0]), ReversalScreensWorld.Annotator);
        var readings = await world.ScalarAsync(Readings);
        var opened = await OpenAsync(world, items[0], ("leituras", "0"));
        var notAccepted = await world.GetAsync(ScreenPaths.MarkingItemOf(outOfTheStock), ReversalScreensWorld.Annotator);
        var missing = await world.GetAsync(Missing, ReversalScreensWorld.Annotator);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.NotFound), (reached.Status, notAccepted.Status));
        Assert.Contains("<h1>Anotar</h1>", reached.Page, StringComparison.Ordinal);
        Assert.Contains(author, reached.Page, StringComparison.Ordinal);
        Assert.DoesNotContain($"zqx {author} abre", reached.Page, StringComparison.Ordinal);
        Assert.Contains($"zqx {author} abre", opened.Page, StringComparison.Ordinal);
        Assert.Equal(WithoutAddress(missing.Page), WithoutAddress(notAccepted.Page));
        Assert.Equal(("0", "1"), (readings, await world.ScalarAsync(Readings)));
        Assert.Equal(
            $"{ReversalScreensWorld.Annotator}|person|{ReversalScreensWorld.Annotator}|route_not_reached|anotar/itens/id", await world.ScalarAsync(Refusals));
    }

    [DatabaseFact]
    public async Task OtherFunctionsGetAnAddressThatDoesNotExist()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var items = await world.MaterialAsync("document", ("zqx secao unica", new ItemStructure(0)));

        var curating = await world.GetAsync(ScreenPaths.MarkingItemOf(items[0]));
        var posted = await world.PostAsync(ScreenPaths.MarkingItemOf(items[0]), new Dictionary<string, string> { ["leituras"] = "0" });
        var missing = await world.GetAsync(Missing);

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (curating.Status, posted.Status));
        Assert.Equal(WithoutAddress(missing.Page), WithoutAddress(curating.Page));
        Assert.DoesNotContain("zqx secao unica", curating.Page, StringComparison.Ordinal);
        Assert.Equal("0", await world.ScalarAsync(Readings));
    }

    [DatabaseFact]
    public async Task EachFormShowsItsStructure()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var (first, second, commenter) = (ItemTexts.Marker(), ItemTexts.Marker(), ItemTexts.Marker());
        var conversation = await world.MaterialAsync("conversation", ("zqx primeira", Said(0, first)), ("zqx resposta", Said(1, second) with { RepliesTo = 0 }));
        var comment = await world.MaterialAsync("comment", ("zqx comentario", new ItemStructure(0, SaidAt: Eight, AuthorMarker: commenter)));
        var unsigned = await world.MaterialAsync("comment", ("zqx comentario antigo", new ItemStructure(0, SaidAt: Eight)));
        var silent = await world.MaterialAsync("conversation", ("zqx mensagem antiga", new ItemStructure(0, SaidAt: Eight)));
        var document = await world.MaterialAsync("document", ("zqx secao um", new ItemStructure(0)), ("zqx secao dois", new ItemStructure(1)));
        var sequence = await world.MaterialAsync("labeled_sequence", ("zqx trecho um", new ItemStructure(0)), ("zqx trecho dois", new ItemStructure(1)));
        var before = await world.MaterialAsync("document", ("zqx sem estrutura", null));

        var talk = (await world.GetAsync(ScreenPaths.MarkingItemOf(conversation[1]), ReversalScreensWorld.Annotator)).Page;
        var said = (await world.GetAsync(ScreenPaths.MarkingItemOf(comment[0]), ReversalScreensWorld.Annotator)).Page;
        var unsignedSaid = (await world.GetAsync(ScreenPaths.MarkingItemOf(unsigned[0]), ReversalScreensWorld.Annotator)).Page;
        var silentTalk = (await world.GetAsync(ScreenPaths.MarkingItemOf(silent[0]), ReversalScreensWorld.Annotator)).Page;
        var sections = (await world.GetAsync(ScreenPaths.MarkingItemOf(document[0]), ReversalScreensWorld.Annotator)).Page;
        var passages = (await world.GetAsync(ScreenPaths.MarkingItemOf(sequence[1]), ReversalScreensWorld.Annotator)).Page;
        var undeclared = (await world.GetAsync(ScreenPaths.MarkingItemOf(before[0]), ReversalScreensWorld.Annotator)).Page;
        var readings = await world.ScalarAsync(Readings);
        var passagesRead = (await OpenAsync(world, sequence[1], ("leituras", "0"))).Page;
        var undeclaredRead = (await OpenAsync(world, before[0], ("leituras", "0"))).Page;

        Assert.Contains(first, talk, StringComparison.Ordinal);
        Assert.Contains($"{second}, em resposta à mensagem 1", talk, StringComparison.Ordinal);
        Assert.Contains("datetime=\"2031-03-04T08:01:00.0000000+00:00\"", talk, StringComparison.Ordinal);
        Assert.DoesNotContain(ReversalScreensWorld.Original, talk, StringComparison.Ordinal);
        Assert.Contains($"Comentário de {commenter}", said, StringComparison.Ordinal);
        Assert.Contains("Comentário, autoria não declarada", unsignedSaid, StringComparison.Ordinal);
        Assert.Contains("Mensagem 1 de 1, autoria não declarada", silentTalk, StringComparison.Ordinal);
        Assert.Contains("datetime=\"2031-03-04T08:00:00.0000000+00:00\"", said, StringComparison.Ordinal);
        Assert.Contains("Seção 1 de 2", sections, StringComparison.Ordinal);
        Assert.Contains("Seção 2 de 2", sections, StringComparison.Ordinal);
        Assert.Contains("Trecho 2 de 2", passages, StringComparison.Ordinal);
        Assert.Contains("Estrutura não declarada", undeclared, StringComparison.Ordinal);
        Assert.Equal("0", readings);
        Assert.Contains("<blockquote class=\"sample__text\">zqx trecho dois</blockquote>", passagesRead, StringComparison.Ordinal);
        Assert.Contains("zqx sem estrutura", undeclaredRead, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task SearchRecordsEachItemOpened()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var author = ItemTexts.Marker();
        var items = await world.MaterialAsync(
            "conversation",
            [.. Enumerable.Range(0, 6).Select(at => (at is 1 or 5 ? $"zqx mensagem {at} com zqxachado" : $"zqx mensagem {at}", Said(at, author)))]);

        var block = await OpenAsync(world, items[0], ("leituras", "0"));
        var ofTheBlock = await world.ScalarAsync(Readings);
        var search = await OpenAsync(world, items[0], ("leituras", "4"), ("busca", "zqxachado"), ("acao", "buscar"));
        var ofTheSearch = (await world.ScalarAsync(Readings), await world.ScalarAsync(ItemsRead));
        var next = await OpenAsync(world, items[0], ("leituras", "10"), ("busca", "zqxachado"), ("bloco", "2"));

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK), (block.Status, search.Status, next.Status));
        Assert.Equal(("4", ("10", "6"), "12"), (ofTheBlock, ofTheSearch, await world.ScalarAsync(Readings)));
        Assert.Contains("2 ocorrências de “zqxachado”: 1 neste bloco, 1 no bloco 2.", search.Page, StringComparison.Ordinal);
        Assert.Contains("<mark>zqxachado</mark>", search.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("zqx mensagem 5", search.Page, StringComparison.Ordinal);
        Assert.Contains("1 ocorrência de “zqxachado” neste bloco.", next.Page, StringComparison.Ordinal);
        Assert.Contains("zqx mensagem 5 com <mark>zqxachado</mark>", next.Page, StringComparison.Ordinal);
    }

    // CA-6: what the reading records and what the host logs name the item and the person, never the text read nor the term searched.
    [DatabaseFact]
    public async Task ReadingRecordsAndLogsNothingOfTheTextNorOfTheTerm()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var author = ItemTexts.Marker();
        var items = await world.MaterialAsync("conversation", ("zqxsigilo um", Said(0, author)), ("zqxsigilo dois", Said(1, author)));

        var block = await OpenAsync(world, items[0], ("leituras", "0"));
        var search = await OpenAsync(world, items[0], ("leituras", "2"), ("busca", "zqxsigilo"), ("acao", "buscar"));
        var recorded = await world.ScalarAsync("SELECT count(*)::text FROM public.custody_event e WHERE row_to_json(e)::text ILIKE '%zqxsigilo%'");

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK, "4"), (block.Status, search.Status, await world.ScalarAsync(Readings)));
        Assert.Contains("zqxsigilo um", block.Page, StringComparison.Ordinal);
        Assert.Equal("0", recorded);
        Assert.NotEmpty(world.Log.Lines);
        Assert.DoesNotContain(world.Log.Lines, line => line.Contains("zqxsigilo", StringComparison.OrdinalIgnoreCase));
    }

    [DatabaseFact]
    public async Task PostSentAgainAndTheAddressReadNothing()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var author = ItemTexts.Marker();
        var items = await world.MaterialAsync("conversation", [.. Enumerable.Range(0, 6).Select(at => ($"zqx mensagem {at}", Said(at, author)))]);

        var first = await OpenAsync(world, items[0], ("leituras", "0"));
        var again = await OpenAsync(world, items[0], ("leituras", "0"));
        var page = await world.GetAsync(ScreenPaths.MarkingItemOf(items[0]), ReversalScreensWorld.Annotator);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.Conflict, HttpStatusCode.OK), (first.Status, again.Status, page.Status));
        Assert.Equal("4", await world.ScalarAsync(Readings));
        Assert.Contains("O bloco já foi aberto desta página", again.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("zqx mensagem 0", again.Page, StringComparison.Ordinal);
        Assert.Contains("name=\"leituras\" value=\"4\"", page.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task OrderAndAuthorPostedNarrowWhatTheBlockOpens()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var (first, second) = (ItemTexts.Marker(), ItemTexts.Marker());
        var items = await world.MaterialAsync("conversation", ("zqx fala zero", Said(0, first)), ("zqx fala um", Said(1, second)), ("zqx fala dois", Said(2, first)));

        var narrowed = (await OpenAsync(world, items[0], ("leituras", "0"), ("ordem", "recentes"), ("autor", first))).Page;

        Assert.Equal("2", await world.ScalarAsync(Readings));
        Assert.DoesNotContain("zqx fala um", narrowed, StringComparison.Ordinal);
        var (newest, oldest) = (narrowed.IndexOf("zqx fala dois", StringComparison.Ordinal), narrowed.IndexOf("zqx fala zero", StringComparison.Ordinal));
        Assert.True(newest >= 0 && newest < oldest, "The newest message of the author comes first.");
    }

    private static Task<Reply> OpenAsync(ReversalScreensWorld world, long item, params (string Key, string Value)[] fields) =>
        world.PostAsync(ScreenPaths.MarkingItemOf(item), fields.ToDictionary(field => field.Key, field => field.Value), ReversalScreensWorld.Annotator);

    private static ItemStructure Said(int position, string author) => new(position, SaidAt: Eight.AddMinutes(position), AuthorMarker: author);

    private static string WithoutAddress(string page) => AddressOfTheSelector().Replace(page, string.Empty);

    [GeneratedRegex("action=\"[^\"]*\"", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex AddressOfTheSelector();
}
