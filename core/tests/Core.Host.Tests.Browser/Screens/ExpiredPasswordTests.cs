using System.Text.RegularExpressions;
using Core.Host.Tests.Browser.Fixtures;
using Core.Persistence.People;
using Microsoft.Playwright;
using static Core.Host.Tests.Browser.Screens.NoticePages;
using static Microsoft.Playwright.Assertions;

namespace Core.Host.Tests.Browser.Screens;

/// <summary>
/// A password another person set (issue 1133) in a real Chromium, over the host with the real gates and the real act of the administration: the entry leads to the change of the password,
/// which says why and offers no way back; any other page leads there again and a route of JSON is refused; once the person changes it, the screens of the function open, on the phone
/// and on the desktop.
/// </summary>
[Trait("Category", "Browser")]
public sealed class ExpiredPasswordTests(BrowserFixture browser, SoundNoticeHostFixture sound) : IClassFixture<SoundNoticeHostFixture>
{
    private const string GivenPassword = "ZQX-SENHA-DADA-1133";
    private const string OwnPassword = "ZQX-SENHA-PROPRIA-1133";
    private const string ChangeRoute = "/minha-conta/senha";
    private const int StatusForbidden = 403;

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
        foreach (var other in new[] { List, "/minha-conta", "/" })
        {
            _ = await person.Page.GotoAsync(other);
            await Expect(person.Page).ToHaveURLAsync(new Regex($"{ChangeRoute}$", RegexOptions.None, TimeSpan.FromSeconds(1)));
        }

        var json = await person.Page.Context.APIRequest.GetAsync(new Uri(new Uri(person.Page.Url), "/account/sessions").AbsoluteUri);
        Assert.Equal(StatusForbidden, json.Status);
    }

    [Fact]
    public async Task OnceThePersonChangesThePasswordTheScreensOfTheFunctionOpen()
    {
        await using var person = await EnterWithAPasswordAnotherSetAsync();

        await ChangeFirstAsync(person, GivenPassword, OwnPassword);
        _ = await person.Page.GotoAsync(List);

        await Expect(person.Page).ToHaveURLAsync(new Regex($"{List}$", RegexOptions.None, TimeSpan.FromSeconds(1)));
        await Expect(person.Page.GetByRole(AriaRole.Heading, new() { Name = "Avisos", Level = 1 })).ToBeVisibleAsync();
    }

    private async Task<BrowserTab> EnterWithAPasswordAnotherSetAsync()
    {
        var host = sound.Host;
        var person = await sound.Case.AddPersonAsync(PersonFunctions.Audit, TestContext.Current.CancellationToken);
        await using (var administrator = await ScreenSession.SignedInAsync(browser, host, host.Administrator))
        {
            await ResetPasswordAsync(administrator, person.Id, GivenPassword);
        }

        return await EnterAsync(browser, host, person.Name, GivenPassword);
    }
}
