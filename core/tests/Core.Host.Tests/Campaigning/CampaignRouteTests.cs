using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Core.Host.Campaigning;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Tests.Submissions;
using Core.Persistence.Content;
using Core.Persistence.Content.Emptying;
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
        var typed = await CampaignReady.OfAsync(world);
        string[] read = [ScreenPaths.Campaign, ScreenPaths.CampaignNew, ScreenPaths.CampaignReview, ScreenPaths.CampaignClose];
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
        var typed = await CampaignReady.OfAsync(world);

        var review = await world.PostAsync(ScreenPaths.CampaignReview, typed);

        Assert.Equal(HttpStatusCode.OK, review.Status);
        Assert.Contains("Depois de aberta, nada disto muda.", review.Page, StringComparison.Ordinal);
        AssertDeclared(review.Page);
        Assert.All(typed, field => Assert.Contains($"<input type=\"hidden\" name=\"{field.Key}\" value=\"{field.Value}\"", review.Page, StringComparison.Ordinal));
        Assert.Equal("0", await world.ScalarAsync(Count));
    }

    [DatabaseFact]
    public async Task ReviewAskedForByItsAddressLeadsToTheDeclaration()
    {
        await using var world = await ReversalScreensWorld.StartAsync();

        var asked = await world.GetAsync(ScreenPaths.CampaignReview);

        Assert.Equal((HttpStatusCode.SeeOther, ScreenPaths.CampaignNew), (asked.Status, asked.Location));
    }

    [DatabaseFact]
    public async Task OpenCampaignShowsWhatWasDeclaredAndOffersNoChange()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var typed = await CampaignReady.OfAsync(world);

        var opened = await world.PostAsync(ScreenPaths.Campaign, typed);
        var shown = await world.GetAsync(ScreenPaths.Campaign);
        var again = await world.GetAsync(ScreenPaths.CampaignNew);
        var second = await world.PostAsync(ScreenPaths.Campaign, typed);

        Assert.Equal((HttpStatusCode.SeeOther, ScreenPaths.Campaign), (opened.Status, opened.Location));
        Assert.Contains($"Aberta em {await world.ScalarAsync(Today)}", shown.Page, StringComparison.Ordinal);
        Assert.Contains("0 de 3 itens decididos", shown.Page, StringComparison.Ordinal);
        Assert.Contains(CampaignScreen.HowToChange, shown.Page, StringComparison.Ordinal);
        Assert.Contains($"href=\"{ScreenPaths.CampaignAssignment}\"", shown.Page, StringComparison.Ordinal);
        AssertDeclared(shown.Page);
        Assert.DoesNotContain($"method=\"post\" action=\"{ScreenPaths.Campaign}", shown.Page, StringComparison.Ordinal);
        Assert.Equal((HttpStatusCode.SeeOther, ScreenPaths.Campaign), (again.Status, again.Location));
        Assert.Contains("já há uma campanha aberta neste domínio", second.Page, StringComparison.Ordinal);
        Assert.Equal("1", await world.ScalarAsync(Count));
    }

    [DatabaseFact]
    public async Task PointLeftOutIsNamedOnItsFieldWithTheRestAsTyped()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var typed = await CampaignReady.OfAsync(world);
        typed.RemoveAll(field => field.Key == CampaignTyped.PairField);

        var refused = await world.PostAsync(ScreenPaths.CampaignReview, typed);
        var forced = await world.PostAsync(ScreenPaths.Campaign, typed);

        Assert.Contains($"{CampaignFormScreen.NotReviewed}:", refused.Page, StringComparison.Ordinal);
        Assert.DoesNotContain(CampaignFormScreen.NotOpened, refused.Page, StringComparison.Ordinal);
        Assert.Contains($"{CampaignFormScreen.NotOpened}:", forced.Page, StringComparison.Ordinal);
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
        var typed = await CampaignReady.OfAsync(world);

        var back = await world.PostAsync(ScreenPaths.Campaign, [.. typed, new(CampaignReviewScreen.ChangeField, "sim")]);

        Assert.Equal(HttpStatusCode.OK, back.Status);
        Assert.Contains($"<h1>{CampaignFormScreen.Title}</h1>", back.Page, StringComparison.Ordinal);
        Assert.Contains("value=\"0,70\"", back.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("field__error", back.Page, StringComparison.Ordinal);
        Assert.Equal("0", await world.ScalarAsync(Count));
    }

    [DatabaseFact]
    public async Task ItemEmptiedAfterTheReviewGivesTheDeclarationBackSayingSo()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var reviewed = await CampaignReady.OfAsync(world);
        var item = long.Parse(await world.ScalarAsync("SELECT min(id)::text FROM content.item_text"), CultureInfo.InvariantCulture);
        var emptied = await new ContentEmptier(world.Submissions.DataSource).EmptyAsync(
            new ItemEmptying(ContentActor.Person(world.Curator), SubmissionWorld.Domain, item, EmptyingMotive.ContractRequirement, "PROT-2026/0042"), TestContext.Current.CancellationToken);

        var refused = await world.PostAsync(ScreenPaths.Campaign, reviewed);

        Assert.Equal(EmptyingOutcome.Emptied, emptied.Outcome);
        await AssertGivenBackAsync(world, refused, CampaignFormScreen.ItemsChanged);
    }

    [DatabaseFact]
    public async Task AnotherItemInThePlaceOfOneEmptiedAfterTheReviewGivesTheDeclarationBackSayingSo()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var reviewed = await CampaignReady.OfAsync(world);
        var item = long.Parse(await world.ScalarAsync("SELECT min(id)::text FROM content.item_text"), CultureInfo.InvariantCulture);
        _ = await new ContentEmptier(world.Submissions.DataSource).EmptyAsync(
            new ItemEmptying(ContentActor.Person(world.Curator), SubmissionWorld.Domain, item, EmptyingMotive.ContractRequirement, "PROT-2026/0042"), TestContext.Current.CancellationToken);
        _ = await world.UnassignedAsync("comment", ("zqx quatro", null));

        await AssertGivenBackAsync(world, await world.PostAsync(ScreenPaths.Campaign, reviewed), CampaignFormScreen.ItemsChanged);
    }

    [DatabaseTheory]
    [InlineData(CampaignTyped.VersionField)]
    [InlineData(CampaignTyped.ItemsField)]
    public async Task DeclarationSentWithoutWhatTheReviewShowedIsReviewedAndNotOpened(string left)
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var typed = await CampaignReady.OfAsync(world);
        _ = typed.RemoveAll(field => field.Key == left);

        var answer = await world.PostAsync(ScreenPaths.Campaign, typed);

        Assert.Equal((HttpStatusCode.OK, "0"), (answer.Status, await world.ScalarAsync(Count)));
        Assert.Contains($"<h1>{CampaignReviewScreen.Title}</h1>", answer.Page, StringComparison.Ordinal);
        Assert.Contains($"name=\"{left}\"", answer.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task WhoStopsAnnotatingAfterTheReviewGivesTheDeclarationBackSayingSo()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var reviewed = await CampaignReady.OfAsync(world);
        await SeededGrants.RevokeAsync(world.Submissions.Database, ReversalScreensWorld.Annotator, SubmissionWorld.NameOf(SubmissionWorld.Domain));

        await AssertGivenBackAsync(world, await world.PostAsync(ScreenPaths.Campaign, reviewed), CampaignFormScreen.OneLeft);
    }

    [DatabaseFact]
    public async Task AnotherVersionOfTheTaxonomyAfterTheReviewGivesTheDeclarationBackSayingSo()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var reviewed = await CampaignReady.OfAsync(world);

        // The page was shown by a server that ran with another version.
        reviewed = [.. reviewed.Where(field => field.Key != CampaignTyped.VersionField), new(CampaignTyped.VersionField, "zqx-outra-versao")];

        await AssertGivenBackAsync(world, await world.PostAsync(ScreenPaths.Campaign, reviewed), CampaignFormScreen.VersionChanged);
    }

    [DatabaseFact]
    public async Task ClosingSaysHowManyItemsLack()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var typed = await CampaignReady.OfAsync(world);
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
        _ = await world.PostAsync(ScreenPaths.Campaign, await CampaignReady.OfAsync(world));

        var sent = await world.PostAsync(ScreenPaths.CampaignClose, [new(CampaignCloseScreen.CampaignField, "999999")]);

        Assert.Equal((HttpStatusCode.SeeOther, ScreenPaths.Campaign), (sent.Status, sent.Location));
        Assert.Equal("0", await world.ScalarAsync(Closed));
    }

    [DatabaseFact]
    public async Task ChainThatRefusesTheOpeningOpensNothingAndSaysSo()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var typed = await CampaignReady.OfAsync(world);
        await world.RefuseInTheChainAsync("campaign_opened");

        var opened = await world.PostAsync(ScreenPaths.Campaign, typed);

        Assert.Equal((HttpStatusCode.ServiceUnavailable, "0"), (opened.Status, await world.ScalarAsync(Count)));
        Assert.Contains("nada foi aberto", opened.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task ChainThatRefusesTheClosingKeepsTheCampaignOpenAndSaysSo()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        _ = await world.PostAsync(ScreenPaths.Campaign, await CampaignReady.OfAsync(world));
        await world.RefuseInTheChainAsync("campaign_closed");

        var closing = await world.PostAsync(ScreenPaths.CampaignClose, [new(CampaignCloseScreen.CampaignField, await world.ScalarAsync("SELECT max(id)::text FROM content.campaign"))]);

        Assert.Equal((HttpStatusCode.ServiceUnavailable, "1", "0"), (closing.Status, await world.ScalarAsync(Count), await world.ScalarAsync(Closed)));
        Assert.Contains("a campanha continua aberta", closing.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task ShareWithoutEnoughNewItemsIsRefusedWithTheLargestAndTheWaysOut()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var typed = await CampaignReady.OfAsync(world);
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

    private static async Task AssertGivenBackAsync(ReversalScreensWorld world, Reply refused, string said)
    {
        Assert.Equal(HttpStatusCode.OK, refused.Status);
        Assert.Contains(said, refused.Page, StringComparison.Ordinal);
        Assert.Contains("value=\"0,70\"", refused.Page, StringComparison.Ordinal);
        Assert.Equal("0", await world.ScalarAsync(Count));
    }

    private static void AssertDeclared(string page)
    {
        AssertFact("Forma", "Comentário", page);
        AssertFact("Itens", $"3{CampaignFacts.OnlyOfTheForm}", page);
        AssertFact("Quem anota", "2 pessoas, treinadas e qualificadas: zqx-active, zqx-anotadora-b", page);
        AssertFact("Em dupla", "50%: 2 itens", page);
        AssertFact("Voltam à mesma pessoa", "10% dos itens de cada pessoa, depois de 14 dias", page);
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
        Assert.Matches($"<dt>{term}</dt>\\s*<dd>{Regex.Escape(said)}</dd>", page);
}
