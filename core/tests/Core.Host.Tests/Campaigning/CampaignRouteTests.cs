using System.Globalization;
using System.Net;
using Core.Host.Campaigning;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Tests.Submissions;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests.Campaigning;

/// <summary>
/// The campaign behind the real gates and the real routes: only the curation of the domain reaches it, a point left out comes back named with the rest as typed, the page before the opening
/// shows everything that freezes, what is open is shown as it was declared and is never edited, and the closing says what is lacking.
/// </summary>
[Trait("Category", "Database")]
public sealed class CampaignRouteTests
{
    private const string Missing = "/zqx-nao-existe-1360";
    private const string Count = "SELECT count(*)::text FROM content.campaign";
    private const string Closed = "SELECT count(*)::text FROM content.campaign WHERE closed_at IS NOT NULL";
    private const string Today = "SELECT to_char(opened_at AT TIME ZONE 'UTC', 'DD/MM/YYYY') FROM content.campaign";

    [DatabaseFact]
    public async Task OnlyCurationReachesTheCampaign()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var typed = await ReadyAsync(world);
        string[] read = [ScreenPaths.Campaign, ScreenPaths.CampaignNew, ScreenPaths.CampaignClose];
        string[] written = [ScreenPaths.Campaign, ScreenPaths.CampaignReview, ScreenPaths.CampaignClose];

        var missing = await world.GetAsync(Missing, ReversalScreensWorld.Annotator);
        foreach (var route in read)
        {
            Assert.Equal(missing.Status, (await world.GetAsync(route, ReversalScreensWorld.Annotator)).Status);
        }

        foreach (var route in written)
        {
            Assert.Equal(missing.Status, (await world.PostAsync(route, typed, ReversalScreensWorld.Annotator)).Status);
        }

        Assert.Equal(HttpStatusCode.NotFound, missing.Status);
        Assert.Equal("0", await world.ScalarAsync(Count));
        Assert.Contains("Nenhuma campanha aberta.", (await world.GetAsync(ScreenPaths.Campaign)).Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task ReviewPageShowsEverythingThatFreezes()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var typed = await ReadyAsync(world);

        var review = await world.PostAsync(ScreenPaths.CampaignReview, typed);

        Assert.Equal(HttpStatusCode.OK, review.Status);
        Assert.Contains("Depois de aberta, nada disto muda.", review.Page, StringComparison.Ordinal);
        AssertDeclared(review.Page);
        Assert.All(typed, field => Assert.Contains($"<input type=\"hidden\" name=\"{field.Key}\" value=\"{field.Value}\"", review.Page, StringComparison.Ordinal));
        Assert.Equal("0", await world.ScalarAsync(Count));
    }

    [DatabaseFact]
    public async Task OpenCampaignShowsWhatWasDeclaredAndOffersNoChange()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var typed = await ReadyAsync(world);

        var opened = await world.PostAsync(ScreenPaths.Campaign, typed);
        var shown = await world.GetAsync(ScreenPaths.Campaign);
        var again = await world.GetAsync(ScreenPaths.CampaignNew);
        var second = await world.PostAsync(ScreenPaths.Campaign, typed);

        Assert.Equal((HttpStatusCode.SeeOther, ScreenPaths.Campaign), (opened.Status, opened.Location));
        Assert.Contains($"Aberta em {await world.ScalarAsync(Today)}", shown.Page, StringComparison.Ordinal);
        Assert.Contains("0 de 3 itens decididos", shown.Page, StringComparison.Ordinal);
        Assert.Contains(CampaignScreen.HowToChange, shown.Page, StringComparison.Ordinal);
        AssertDeclared(shown.Page);
        Assert.DoesNotContain($"method=\"post\" action=\"{ScreenPaths.Campaign}", shown.Page, StringComparison.Ordinal);
        Assert.Equal((HttpStatusCode.SeeOther, ScreenPaths.Campaign), (again.Status, again.Location));
        Assert.Contains("já há uma aberta neste domínio", second.Page, StringComparison.Ordinal);
        Assert.Equal("1", await world.ScalarAsync(Count));
    }

    [DatabaseFact]
    public async Task PointLeftOutIsNamedOnItsFieldWithTheRestAsTyped()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var typed = await ReadyAsync(world);
        typed.RemoveAll(field => field.Key == CampaignTyped.PairField);

        var refused = await world.PostAsync(ScreenPaths.CampaignReview, typed);
        var forced = await world.PostAsync(ScreenPaths.Campaign, typed);

        Assert.All([refused, forced], answer =>
        {
            Assert.Equal(HttpStatusCode.OK, answer.Status);
            Assert.Contains("falta 1 ponto", answer.Page, StringComparison.Ordinal);
            Assert.Contains($"<p id=\"{CampaignTyped.PairField}-erro\" class=\"field__error\" role=\"alert\">Diga a porcentagem, de 0 a 100.</p>", answer.Page, StringComparison.Ordinal);
            Assert.Contains("value=\"0,70\"", answer.Page, StringComparison.Ordinal);
        });
        Assert.Equal("0", await world.ScalarAsync(Count));
    }

    [DatabaseFact]
    public async Task GoingBackFromTheReviewGivesTheDeclarationBackAndOpensNothing()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var typed = await ReadyAsync(world);

        var back = await world.PostAsync(ScreenPaths.Campaign, [.. typed, new(CampaignReviewScreen.ChangeField, "sim")]);

        Assert.Equal(HttpStatusCode.OK, back.Status);
        Assert.Contains($"<h1>{CampaignFormScreen.Title}</h1>", back.Page, StringComparison.Ordinal);
        Assert.Contains("value=\"0,70\"", back.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("field__error", back.Page, StringComparison.Ordinal);
        Assert.Equal("0", await world.ScalarAsync(Count));
    }

    [DatabaseFact]
    public async Task ClosingSaysHowManyItemsLack()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var typed = await ReadyAsync(world);
        _ = await world.PostAsync(ScreenPaths.Campaign, typed);

        var asked = await world.GetAsync(ScreenPaths.CampaignClose);
        var before = await world.ScalarAsync(Closed);
        var closed = await world.PostAsync(ScreenPaths.CampaignClose, [new(CampaignCloseScreen.CampaignField, await world.ScalarAsync("SELECT id::text FROM content.campaign"))]);
        var shown = await world.GetAsync(ScreenPaths.Campaign);

        AssertFact("Itens sem todas as leituras", "3", asked.Page);
        AssertFact("Critério de término", "não atingido", asked.Page);
        Assert.Equal("0", before);
        Assert.Equal((HttpStatusCode.SeeOther, ScreenPaths.Campaign), (closed.Status, closed.Location));
        Assert.Equal("1", await world.ScalarAsync(Closed));
        Assert.Contains("Encerrada em", shown.Page, StringComparison.Ordinal);
        Assert.Contains("critério não atingido", shown.Page, StringComparison.Ordinal);
        Assert.Contains("3 itens sem todas as leituras no encerramento", shown.Page, StringComparison.Ordinal);
        Assert.Contains("Declarar outra campanha", shown.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task PageLeftBehindNeverClosesAnotherCampaign()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        _ = await world.PostAsync(ScreenPaths.Campaign, await ReadyAsync(world));

        var sent = await world.PostAsync(ScreenPaths.CampaignClose, [new(CampaignCloseScreen.CampaignField, "999999")]);

        Assert.Equal((HttpStatusCode.SeeOther, ScreenPaths.Campaign), (sent.Status, sent.Location));
        Assert.Equal("0", await world.ScalarAsync(Closed));
    }

    [DatabaseFact]
    public async Task ChainThatRefusesTheOpeningOpensNothingAndSaysSo()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var typed = await ReadyAsync(world);
        await world.RefuseInTheChainAsync("campaign_opened");

        var opened = await world.PostAsync(ScreenPaths.Campaign, typed);

        Assert.Equal((HttpStatusCode.ServiceUnavailable, "0"), (opened.Status, await world.ScalarAsync(Count)));
        Assert.Contains("nada foi aberto", opened.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task ChainThatRefusesTheClosingKeepsTheCampaignOpenAndSaysSo()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        _ = await world.PostAsync(ScreenPaths.Campaign, await ReadyAsync(world));
        await world.RefuseInTheChainAsync("campaign_closed");

        var closing = await world.PostAsync(ScreenPaths.CampaignClose, [new(CampaignCloseScreen.CampaignField, await world.ScalarAsync("SELECT max(id)::text FROM content.campaign"))]);

        Assert.Equal((HttpStatusCode.ServiceUnavailable, "1", "0"), (closing.Status, await world.ScalarAsync(Count), await world.ScalarAsync(Closed)));
        Assert.Contains("a campanha continua aberta", closing.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task ShareWithoutEnoughNewItemsIsRefusedWithTheLargestAndTheWaysOut()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var typed = await ReadyAsync(world);
        _ = await world.PostAsync(ScreenPaths.Campaign, typed);
        _ = await SeededAnnotations.RecordAsync(
            world.Submissions.DataSource, SubmissionWorld.Domain, ReversalScreensWorld.Annotator, long.Parse(await world.ScalarAsync("SELECT min(item_id)::text FROM content.campaign_item"), CultureInfo.InvariantCulture));
        _ = await world.PostAsync(ScreenPaths.CampaignClose, [new(CampaignCloseScreen.CampaignField, await world.ScalarAsync("SELECT id::text FROM content.campaign"))]);

        // Of the three, one was read by one of the only two: two can be paired, and 67% of three would ask for three.
        var reviewed = await world.PostAsync(ScreenPaths.CampaignReview, Sharing("67"));
        var forced = await world.PostAsync(ScreenPaths.Campaign, Sharing("67"));
        var refused = await world.ScalarAsync(Count);
        var opened = await world.PostAsync(ScreenPaths.Campaign, Sharing("66"));

        Assert.All([reviewed, forced], answer => Assert.Contains(
            $"<p id=\"{CampaignTyped.PairField}-erro\" class=\"field__error\" role=\"alert\">Faltam itens que duas das pessoas escolhidas não leram: a maior porcentagem possível é 66. "
            + "Baixe a porcentagem, inclua mais uma pessoa ou acrescente material.</p>",
            answer.Page,
            StringComparison.Ordinal));
        Assert.Equal((HttpStatusCode.OK, "1", HttpStatusCode.SeeOther, "2"), (forced.Status, refused, opened.Status, await world.ScalarAsync(Count)));

        List<KeyValuePair<string, string>> Sharing(string percent) => [.. typed.Where(field => field.Key != CampaignTyped.PairField), new(CampaignTyped.PairField, percent)];
    }

    // Three comments accepted, a second person who annotates and a taxonomy in force: what a campaign needs of the domain, and its declaration as the form sends it.
    private static async Task<List<KeyValuePair<string, string>>> ReadyAsync(ReversalScreensWorld world)
    {
        _ = await world.UnassignedAsync("comment", ("zqx um", null), ("zqx dois", null), ("zqx tres", null));
        await world.LoadTaxonomyAsync();
        var database = world.Submissions.Database;
        await database.RunAsOwnerAsync("INSERT INTO public.person (name, function_name) VALUES ('zqx-anotadora-b', 'Anotação')");
        var second = long.Parse(await world.ScalarAsync("SELECT id::text FROM public.person WHERE name = 'zqx-anotadora-b'"), CultureInfo.InvariantCulture);
        await SeededGrants.GrantAsync(database, second, SubmissionWorld.NameOf(SubmissionWorld.Domain), "Anotação");
        return
        [
            new(CampaignTyped.FormField, "comment"),
            new(CampaignTyped.WhoField, ReversalScreensWorld.Annotator.ToString(CultureInfo.InvariantCulture)),
            new(CampaignTyped.WhoField, second.ToString(CultureInfo.InvariantCulture)),
            new(CampaignTyped.PairField, "50"),
            new(CampaignTyped.FloorField, "0,70"),
            new(CampaignTyped.RepeatField, "10"),
            new(CampaignTyped.DaysField, "14"),
            new(CampaignTyped.CountsField, CampaignTyped.Kinds),
            new(CampaignTyped.CountsField, CampaignTyped.Axes),
            new(CampaignTyped.SuggestionField, CampaignTyped.No),
            new(CampaignTyped.StopField, CampaignTyped.AllDecided),
        ];
    }

    private static void AssertDeclared(string page)
    {
        AssertFact("Forma", "Comentário", page);
        AssertFact("Itens", "3", page);
        AssertFact("Quem anota", "2 pessoas, treinadas e qualificadas: zqx-active, zqx-anotadora-b", page);
        AssertFact("Em dupla", "50%: 2 itens", page);
        AssertFact("Voltam à mesma pessoa", "10%: 1 item, depois de 14 dias", page);
        AssertFact("Conta como divergência", "categorias, dimensões", page);
        AssertFact("Sugestão na tela", "Não", page);
        AssertFact("Termina", "Com todos os itens decididos", page);
        AssertFact("Piso de concordância", "0,70, só informativo", page);
        Assert.Contains("<dt>Taxonomia</dt>", page, StringComparison.Ordinal);
        Assert.Contains("Coincidência parcial vale a parte comum dividida pelo total marcado.", page, StringComparison.Ordinal);
        Assert.Contains("Dois trechos só coincidem com os mesmos limites.", page, StringComparison.Ordinal);
        Assert.Contains("uma terceira pessoa escolhe uma das leituras, inteira, ou declara o item não decidível, sempre com motivo.", page, StringComparison.Ordinal);
    }

    private static void AssertFact(string term, string said, string page) =>
        Assert.Matches($"<dt>{term}</dt>\\s*<dd>{System.Text.RegularExpressions.Regex.Escape(said)}</dd>", page);
}
