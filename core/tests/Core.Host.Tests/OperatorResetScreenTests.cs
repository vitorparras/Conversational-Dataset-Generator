using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Persistence.People;

namespace Core.Host.Tests;

/// <summary>
/// The page of the reset of the password of another person (issues 110, 600 and 1282), rendered as the server renders it: the confirmation tells the sessions it ends, the password that
/// stops, the term of the link and how it goes, never promising an e-mail when none can go, and posts back the links it saw issued; the answer says how many sessions ended and shows the
/// link only when it goes by hand, once, read-only; a post from a page older than another reset says nothing was done; and the list of people leads to the reset of each active person
/// but the one who administers.
/// </summary>
public sealed class OperatorResetScreenTests
{
    private const string Link = "https://zqx-nucleo.example.test/senha/definir?codigo=ZQX-CODIGO-DO-LINK";

    [Fact]
    public void TheAddressOfTheResetOfAPersonCarriesItsIdentifier() => Assert.Equal("/pessoas/7/reposicao", OperatorResetEndpoint.Of(7));

    [Fact]
    public async Task TheConfirmationTellsTheFactsOfTheResetAndPostsTheLinksItSaw()
    {
        var page = await ShownAsync(new OperatorResetScreen.Shown(7, "zqx-pessoa", Active: true, Mails: true), Facts(open: 2, issued: 5));
        var document = await ParsedAsync(page);

        Assert.Equal("Repor a senha de zqx-pessoa?", document.QuerySelector("h1")?.TextContent);
        ScreenPattern.TitleHasAtMostFiveWords(page);
        Assert.Equal(
            ["Sessões abertas: 2, que terminam agora", "Senha atual: Deixa de valer agora", "Link: Vale uma vez, por 24 horas, e só o mais novo", "Entrega: Por e-mail, ao endereço que zqx-pessoa cadastrou"],
            document.QuerySelectorAll(".facts__item").Select(fact => $"{fact.QuerySelector("dt")?.TextContent.Trim()}: {fact.QuerySelector("dd")?.TextContent.Trim()}"));
        Assert.Equal("/pessoas/7/reposicao", document.QuerySelector("form")?.GetAttribute("action"));
        Assert.Equal("5", document.QuerySelector($"input[type=hidden][name={OperatorResetScreen.SeenKey}]")?.GetAttribute("value"));
        Assert.Equal(["Repor e enviar o link", "Voltar"], document.QuerySelectorAll(".actions .button").Select(action => action.TextContent.Trim()));
        Assert.Equal("Quem vê a senha nova", document.QuerySelector("details.more summary")?.TextContent);
    }

    [Theory]
    [InlineData(0, "Nenhuma")]
    [InlineData(1, "1, que termina agora")]
    [InlineData(3, "3, que terminam agora")]
    public async Task TheConfirmationCountsTheOpenSessions(int open, string told)
    {
        var page = await ShownAsync(new OperatorResetScreen.Shown(7, "zqx-pessoa", Active: true, Mails: true), Facts(open, issued: 0));

        Assert.Equal(told, (await ParsedAsync(page)).QuerySelector(".facts__item dd")?.TextContent.Trim());
    }

    [Theory]
    [InlineData(1, 0, "1 hora")]
    [InlineData(24, 0, "24 horas")]
    [InlineData(0, 1, "1 minuto")]
    [InlineData(0, 30, "30 minutos")]
    [InlineData(1, 30, "90 minutos")]
    public void TheTermOfTheLinkIsSaidInHoursOrElseInMinutes(int hours, int minutes, string said) =>
        Assert.Equal(said, OperatorResetScreen.LifetimeText(new TimeSpan(hours, minutes, 0)));

    [Fact]
    public async Task WithoutMailNoScreenPromisesAMessage()
    {
        var subject = new OperatorResetScreen.Shown(7, "zqx-pessoa", Active: true, Mails: false);

        var confirmation = await ShownAsync(subject, Facts(open: 1, issued: 0));
        var answer = await ShownAsync(subject, reset: new OperatorResetScreen.Answer(1, Link, MailFailed: false));

        Assert.Equal("Em mão: o link aparece nesta página uma única vez", (await ParsedAsync(confirmation)).QuerySelectorAll(".facts__item dd")[3].TextContent.Trim());
        Assert.Contains("Repor e mostrar o link", confirmation, StringComparison.Ordinal);
        Assert.All(new[] { confirmation, answer }, page =>
        {
            Assert.DoesNotContain("Por e-mail", page, StringComparison.Ordinal);
            Assert.DoesNotContain("enviar", page, StringComparison.Ordinal);
            Assert.DoesNotContain("foi para o e-mail", page, StringComparison.Ordinal);
        });
        var document = await ParsedAsync(answer);
        Assert.Equal("zqx-pessoa", document.QuerySelector("h1")?.TextContent);
        Assert.Equal(
            ["Registrado: 1 sessão terminou, e a senha anterior não vale mais.", "Aviso: zqx-pessoa não recebe o link por e-mail; entregue este link em mão."],
            document.QuerySelectorAll(".notice p").Select(notice => notice.TextContent.Trim()));
        Assert.Equal(Link, document.QuerySelector("#link-reposicao")?.GetAttribute("value"));
        Assert.True(document.QuerySelector("#link-reposicao")?.HasAttribute("readonly"));
        Assert.Contains("Ele aparece só agora e não volta a aparecer.", answer, StringComparison.Ordinal);
        Assert.Equal("Já entreguei", document.QuerySelector(".actions .button")?.TextContent.Trim());
        Assert.Null(document.QuerySelector("form"));
    }

    [Theory]
    [InlineData(0, "nenhuma sessão estava aberta")]
    [InlineData(2, "2 sessões terminaram")]
    public async Task ALinkSentByMailNeverAppears(int ended, string told)
    {
        var page = await ShownAsync(new OperatorResetScreen.Shown(7, "zqx-pessoa", Active: true, Mails: true), reset: new OperatorResetScreen.Answer(ended, Link: null, MailFailed: false));
        var document = await ParsedAsync(page);

        Assert.Equal($"Registrado: o link foi para o e-mail de zqx-pessoa, {told} e a senha anterior não vale mais.", document.QuerySelector(".notice p")?.TextContent.Trim());
        Assert.Equal("Voltar às pessoas", document.QuerySelector(".actions .button")?.TextContent.Trim());
        Assert.DoesNotContain("/senha/definir", page, StringComparison.Ordinal);
        Assert.Null(document.QuerySelector("input#link-reposicao"));
    }

    [Fact]
    public async Task AMailThatFailedIsSaidAndTheLinkIsHandedOver()
    {
        var page = await ShownAsync(new OperatorResetScreen.Shown(7, "zqx-pessoa", Active: true, Mails: false), reset: new OperatorResetScreen.Answer(3, Link, MailFailed: true));
        var document = await ParsedAsync(page);

        ScreenPattern.TitleHasAtMostFiveWords(page);
        ScreenPattern.NoticesSayOneSentence(page);
        ScreenPattern.SentencesAreShort(page);
        Assert.Equal(
            ["Registrado: 3 sessões terminaram, e a senha anterior não vale mais.", "Erro: o e-mail não saiu; entregue este link em mão."],
            document.QuerySelectorAll(".notice p").Select(notice => notice.TextContent.Trim()));
        Assert.Equal(Link, document.QuerySelector("#link-reposicao")?.GetAttribute("value"));
        Assert.Equal("Já entreguei", document.QuerySelector(".actions .button")?.TextContent.Trim());
    }

    [Fact]
    public async Task APostFromAPageShownBeforeAnotherResetSaysNothingWasDone()
    {
        var page = await ScreenPattern.RenderAsync(typeof(OperatorResetScreen), new Dictionary<string, object?>
        {
            ["Subject"] = new OperatorResetScreen.Shown(7, "zqx-pessoa", Active: true, Mails: false),
            ["Stale"] = true,
        });
        var document = await ParsedAsync(page);

        Assert.Equal("Aviso: a senha já foi reposta depois que a página abriu, e nenhum link novo saiu.", document.QuerySelector(".notice p")?.TextContent.Trim());
        Assert.Null(document.QuerySelector("form"));
        Assert.Null(document.QuerySelector("#link-reposicao"));
    }

    [Fact]
    public async Task ADeactivatedPersonHasNoForm()
    {
        var page = await ShownAsync(new OperatorResetScreen.Shown(7, "zqx-pessoa", Active: false, Mails: false), Facts(open: 0, issued: 0));

        Assert.Contains("Pessoa desativada, sem senha a repor.", page, StringComparison.Ordinal);
        Assert.DoesNotContain("<form", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheListLeadsToTheResetOfEachActivePersonButTheOneWhoAdministers()
    {
        ListedPerson[] listed =
        [
            new(3, "zqx-ativa", PersonFunctions.Accepted[0], Active: true),
            new(4, "zqx-inativa", PersonFunctions.Accepted[0], Active: false),
            new(5, "zqx-quem-administra", PersonFunctions.Administration, Active: true),
        ];

        var page = await ScreenPattern.RenderAsync(typeof(OperatorsScreen), new Dictionary<string, object?> { ["Page"] = new PersonPage(listed, 3, 1), ["Self"] = 5L });

        Assert.Contains("href=\"/pessoas/3/reposicao\"", page, StringComparison.Ordinal);
        Assert.Contains("Repor a senha de zqx-ativa", page, StringComparison.Ordinal);
        Assert.DoesNotContain("/pessoas/4/reposicao", page, StringComparison.Ordinal);
        Assert.DoesNotContain("/pessoas/5/reposicao", page, StringComparison.Ordinal);
        Assert.Contains("href=\"/pessoas/5/email\"", page, StringComparison.Ordinal);
    }

    private static Task<IHtmlDocument> ParsedAsync(string page) => new HtmlParser().ParseDocumentAsync(page);

    private static OperatorResetScreen.Asked Facts(int open, long issued) => new(open, TimeSpan.FromHours(24), issued);

    private static Task<string> ShownAsync(OperatorResetScreen.Shown person, OperatorResetScreen.Asked? facts = null, OperatorResetScreen.Answer? reset = null) =>
        ScreenPattern.RenderAsync(typeof(OperatorResetScreen), new Dictionary<string, object?> { ["Subject"] = person, ["Facts"] = facts, ["Reset"] = reset });
}
