using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Persistence.People;

namespace Core.Host.Tests;

/// <summary>
/// The page of the reset of the password of another person (issues 110 and 600), rendered as the server renders it: the confirmation says what the reset does and by which channel the link
/// goes, never promising an e-mail when none can go; the answer says how many sessions ended and shows the link only when it goes by hand, once, read-only; a link sent by e-mail never
/// appears; and the list of people leads to the reset of each active person and of no other.
/// </summary>
public sealed class OperatorResetScreenTests
{
    private const string Link = "https://zqx-nucleo.example.test/senha/definir?codigo=ZQX-CODIGO-DO-LINK";

    [Fact]
    public void TheAddressOfTheResetOfAPersonCarriesItsIdentifier() => Assert.Equal("/pessoas/7/reposicao", OperatorResetEndpoint.Of(7));

    [Fact]
    public async Task TheConfirmationPostsToThePageOfThePersonAndSaysTheLinkGoesByMail()
    {
        var page = await ShownAsync(new OperatorResetScreen.Shown(7, "zqx-pessoa", Active: true, Mails: true), reset: null);

        Assert.Contains("Repor a senha de zqx-pessoa?", page, StringComparison.Ordinal);
        ScreenPattern.TitleHasAtMostFiveWords(page);
        Assert.Contains("action=\"/pessoas/7/reposicao\"", page, StringComparison.Ordinal);
        Assert.Contains("vai ao e-mail cadastrado", page, StringComparison.Ordinal);
        Assert.Contains("Você não escolhe nem vê a senha nova.", page, StringComparison.Ordinal);
        ScreenPattern.IsFolded(page, "O link vale uma única vez e por tempo limitado. Uma reposição nova anula o link anterior.");
    }

    [Fact]
    public async Task WithoutMailNoScreenPromisesAMessage()
    {
        var subject = new OperatorResetScreen.Shown(7, "zqx-pessoa", Active: true, Mails: false);

        var confirmation = await ShownAsync(subject, reset: null);
        var answer = await ShownAsync(subject, new OperatorResetScreen.Answer(1, Link, MailFailed: false));

        Assert.Contains("aparece nesta página uma única vez, para entrega em mão", confirmation, StringComparison.Ordinal);
        Assert.All(new[] { confirmation, answer }, page =>
        {
            Assert.DoesNotContain("vai ao e-mail", page, StringComparison.Ordinal);
            Assert.DoesNotContain("enviado", page, StringComparison.Ordinal);
        });
        Assert.Contains("A senha antiga deixou de valer, e 1 sessão foi encerrada.", answer, StringComparison.Ordinal);
        Assert.Contains($"value=\"{Link}\"", answer, StringComparison.Ordinal);
        Assert.Contains("readonly", answer, StringComparison.Ordinal);
        Assert.Contains("Esta é a única vez que ele aparece.", answer, StringComparison.Ordinal);
        Assert.DoesNotContain("<form", answer, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALinkSentByMailNeverAppears()
    {
        var page = await ShownAsync(new OperatorResetScreen.Shown(7, "zqx-pessoa", Active: true, Mails: true), new OperatorResetScreen.Answer(0, Link: null, MailFailed: false));

        Assert.Contains("foi enviado ao e-mail de zqx-pessoa. Ele não aparece aqui.", page, StringComparison.Ordinal);
        Assert.Contains("nenhuma sessão estava aberta.", page, StringComparison.Ordinal);
        Assert.DoesNotContain("/senha/definir", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AMailThatFailedIsSaidAndTheLinkIsHandedOver()
    {
        var page = await ShownAsync(new OperatorResetScreen.Shown(7, "zqx-pessoa", Active: true, Mails: false), new OperatorResetScreen.Answer(3, Link, MailFailed: true));

        Assert.Contains("E-mail não enviado", page, StringComparison.Ordinal);
        ScreenPattern.TitleHasAtMostFiveWords(page);
        ScreenPattern.NoticesSayOneSentence(page);
        ScreenPattern.SentencesAreShort(page);
        Assert.Contains("3 sessões foram encerradas.", page, StringComparison.Ordinal);
        Assert.Contains($"value=\"{Link}\"", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ADeactivatedPersonHasNoForm()
    {
        var page = await ShownAsync(new OperatorResetScreen.Shown(7, "zqx-pessoa", Active: false, Mails: false), reset: null);

        Assert.Contains("Pessoa desativada, sem senha a repor.", page, StringComparison.Ordinal);
        Assert.DoesNotContain("<form", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheListLeadsToTheResetOfEachActivePersonAndOfNoOther()
    {
        ListedPerson[] listed = [new(3, "zqx-ativa", PersonFunctions.Accepted[0], Active: true), new(4, "zqx-inativa", PersonFunctions.Accepted[0], Active: false)];

        var page = await ScreenPattern.RenderAsync(typeof(OperatorsScreen), new Dictionary<string, object?> { ["Page"] = new PersonPage(listed, 2, 1) });

        Assert.Contains("href=\"/pessoas/3/reposicao\"", page, StringComparison.Ordinal);
        Assert.Contains("Repor a senha de zqx-ativa", page, StringComparison.Ordinal);
        Assert.DoesNotContain("/pessoas/4/reposicao", page, StringComparison.Ordinal);
    }

    private static Task<string> ShownAsync(OperatorResetScreen.Shown person, OperatorResetScreen.Answer? reset) =>
        ScreenPattern.RenderAsync(typeof(OperatorResetScreen), new Dictionary<string, object?> { ["Subject"] = person, ["Reset"] = reset });
}
