using System.Text.RegularExpressions;
using Core.Host.Tests.Browser.Fixtures;
using Core.Persistence.Custody;
using Core.Persistence.People;
using Microsoft.Playwright;
using Npgsql;
using static Core.Host.Tests.Browser.Screens.NoticePages;
using static Microsoft.Playwright.Assertions;

namespace Core.Host.Tests.Browser.Screens;

/// <summary>
/// A password another person set (issue 1133) in a real Chromium, over the host with the real gates and a password the administration set after a reset: the entry leads to
/// the change of the password, which says why and offers no way back; any other page leads there again and a route of JSON is refused; once the person changes it, the screens of the
/// function open, on the phone and on the desktop.
/// </summary>
[Trait("Category", "Browser")]
public sealed class ExpiredPasswordTests(BrowserFixture browser, SoundNoticeHostFixture sound) : IClassFixture<SoundNoticeHostFixture>
{
    private const string ChangeRoute = "/minha-conta/senha";
    private const string SessionRoute = "/session";
    private const int StatusForbidden = 403;
    private const int StatusNoContent = 204;

    private readonly string given = PasswordScreenTests.Made("DADA");
    private readonly string own = PasswordScreenTests.Made("PROPRIA");

    [Theory]
    [InlineData(390, 844)]
    [InlineData(1280, 800)]
    public async Task TheEntryLeadsToTheChangeWhichSaysWhyAndOffersNoWayBackAndAnyOtherPageLeadsThereAgain(int width, int height)
    {
        await using var person = await EnterWithAPasswordAnotherSetAsync();
        await person.Page.SetViewportSizeAsync(width, height);

        await Expect(person.Page).ToHaveURLAsync(new Regex($"{ChangeRoute}$", RegexOptions.None, TimeSpan.FromSeconds(1)));
        await Expect(person.Page.Locator(".notice")).ToContainTextAsync("Sua senha foi definida por outra pessoa. Troque-a para continuar.");
        await Expect(person.Page.GetByRole(AriaRole.Link, new() { Name = "Voltar à minha conta" })).ToHaveCountAsync(0);
        await Expect(person.Page.Locator("#cabecalho-abrir")).ToHaveTextAsync("Menu");
        await Expect(person.Page.Locator(".header__notices")).ToHaveCountAsync(0);
        foreach (var other in new[] { List, "/minha-conta", "/" })
        {
            _ = await person.Page.GotoAsync(other);
            await Expect(person.Page).ToHaveURLAsync(new Regex($"{ChangeRoute}$", RegexOptions.None, TimeSpan.FromSeconds(1)));
        }

        var json = await person.Page.Context.APIRequest.GetAsync(new Uri(new Uri(person.Page.Url), SessionRoute).AbsoluteUri);
        Assert.Equal(StatusForbidden, json.Status);
    }

    [Fact]
    public async Task OnceThePersonChangesThePasswordTheScreensOfTheFunctionOpen()
    {
        await using var person = await EnterWithAPasswordAnotherSetAsync();

        await ChangeFirstAsync(person, given, own);
        _ = await person.Page.GotoAsync(List);

        await Expect(person.Page).ToHaveURLAsync(new Regex($"{List}$", RegexOptions.None, TimeSpan.FromSeconds(1)));
        await Expect(person.Page.GetByRole(AriaRole.Heading, new() { Name = "Avisos", Level = 1 })).ToBeVisibleAsync();
        await Expect(person.Page.Locator(".header__notices")).ToHaveCountAsync(1);
        var json = await person.Page.Context.APIRequest.GetAsync(new Uri(new Uri(person.Page.Url), SessionRoute).AbsoluteUri);
        Assert.Equal(StatusNoContent, json.Status);
    }

    private async Task<BrowserTab> EnterWithAPasswordAnotherSetAsync()
    {
        var host = sound.Host;
        var person = await sound.Case.AddPersonAsync(PersonFunctions.Audit, TestContext.Current.CancellationToken);
        await using (var source = NpgsqlDataSource.Create(host.Database.AppConnectionString))
        {
            // A reset leaves its notice, which waits until the screens of the function open; then the administration sets the password, as the registration does.
            var reset = await new PasswordResetLinks(source, new PasswordDerivation(1), TimeSpan.FromHours(1), TimeProvider.System).IssueAsync(
                new LinkRequest(person.Id, host.AdministratorId, SessionsEnded: 0, LinkVia.Manual), TestContext.Current.CancellationToken);
            Assert.Equal(PersonOutcome.Done, reset.Result.Outcome);
            var set = await new PersonCredentials(source, new PasswordDerivation(1)).SetPasswordAsync(
                person.Id, given, CustodyAuthor.Person(host.AdministratorId), TestContext.Current.CancellationToken);
            Assert.Equal(PersonOutcome.Done, set.Outcome);
        }

        return await EnterAsync(browser, host, person.Name, given);
    }
}
