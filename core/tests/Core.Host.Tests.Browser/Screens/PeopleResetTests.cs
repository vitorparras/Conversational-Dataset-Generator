using System.Text.RegularExpressions;
using Core.Host.Tests.Browser.Accessibility;
using Core.Host.Tests.Browser.Fixtures;
using Core.Persistence.People;
using Microsoft.Playwright;
using Npgsql;
using static Core.Host.Tests.Browser.Screens.PeoplePages;
using static Microsoft.Playwright.Assertions;

namespace Core.Host.Tests.Browser.Screens;

/// <summary>
/// The reset of the password of another person by a link (issue 600) in a real Chromium, over the host of the people with no e-mail declared: the list leads to a page of its own that asks
/// for the confirmation and changes nothing; the reset hands the link over once, in the answer of the post, with no cache and never in the address, nor in the log; and the person defines
/// the password by the keyboard alone, on a page with no violation of WCAG 2.1 A and AA in the light and in the dark, at 1280 px and on the width of a phone.
/// </summary>
[Trait("Category", "Browser")]
public sealed class PeopleResetTests(BrowserFixture browser, PeopleHostFixture people) : IClassFixture<PeopleHostFixture>
{
    private const int WideWidth = 1280;
    private const int WideHeight = 800;

    private readonly string chosen = PasswordScreenTests.Made("DEFINIDA");

    [Fact]
    public async Task ResetAsksConfirmationOnItsOwnPage()
    {
        var (name, id) = await NewPersonAsync();
        await using (var source = NpgsqlDataSource.Create(people.Host.Database.AppConnectionString))
        {
            await new PersonEmails(source).SetAsync(id, "zqx-repor@example.test", TestContext.Current.CancellationToken);
        }

        await using var tab = await OpenAsync(browser, people.Host, people.Host.Administrator, $"{List}?nome={name}");

        await tab.Page.GetByRole(AriaRole.Link, new() { Name = $"Repor a senha de {name}" }).ClickAsync();

        await Expect(tab.Page).ToHaveURLAsync(new Regex($"/pessoas/{id}/reposicao$", RegexOptions.None, TimeSpan.FromSeconds(1)));
        await Expect(tab.Page.GetByRole(AriaRole.Heading, new() { Name = $"Repor a senha de {name}?", Level = 1 })).ToBeVisibleAsync();
        await Expect(tab.Page.GetByRole(AriaRole.Button, new() { Name = "Repor a senha" })).ToBeVisibleAsync();
        await Expect(tab.Page.GetByRole(AriaRole.Link, new() { Name = "Voltar sem repor" })).ToBeVisibleAsync();
        await Expect(tab.Page.GetByText("aparece nesta página uma única vez, para entrega em mão")).ToBeVisibleAsync();
        await using var entered = await NoticePages.EnterAsync(browser, people.Host, name, people.Host.Password);
    }

    [Fact]
    public async Task ManualLinkIsShownOnceWithoutCacheAndNotInTheAddress()
    {
        var (name, id) = await NewPersonAsync();
        await using var tab = await OpenAsync(browser, people.Host, people.Host.Administrator, $"/pessoas/{id}/reposicao");

        var answer = await tab.Page.RunAndWaitForResponseAsync(
            () => tab.Page.GetByRole(AriaRole.Button, new() { Name = "Repor a senha" }).ClickAsync(), response => response.Request.Method == "POST");
        var field = tab.Page.GetByLabel($"Link para {name} definir a senha");
        var link = await field.InputValueAsync();
        var code = link[(link.IndexOf("codigo=", StringComparison.Ordinal) + "codigo=".Length)..];

        Assert.Equal((200, "no-store"), (answer.Status, (await answer.AllHeadersAsync())["cache-control"]));
        await Expect(field).ToHaveAttributeAsync("readonly", string.Empty);
        Assert.Matches("^[A-Za-z0-9_-]{43}$", code);
        Assert.DoesNotContain(code, tab.Page.Url, StringComparison.Ordinal);
        _ = await tab.Page.GotoAsync($"/pessoas/{id}/reposicao");
        await Expect(tab.Page.GetByRole(AriaRole.Heading, new() { Name = $"Repor a senha de {name}?", Level = 1 })).ToBeVisibleAsync();
        Assert.DoesNotContain(code, await tab.Page.ContentAsync(), StringComparison.Ordinal);
        Assert.DoesNotContain(code, people.Case.Log, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task PasswordIsDefinedByKeyboardAndPassesTheAccessibilityCheck(string mode)
    {
        var (name, id) = await NewPersonAsync();
        string link;
        await using (var administrator = await ScreenSession.SignedInAsync(browser, people.Host, people.Host.Administrator))
        {
            link = await NoticePages.ResetPasswordAsync(administrator, id);
        }

        var address = new Uri(link);
        await using var tab = await browser.OpenAtAsync(new Uri(address.GetLeftPart(UriPartial.Authority)), address.PathAndQuery);
        await MediaMode.Named(mode).ApplyAsync(tab.Page);
        await tab.Page.SetViewportSizeAsync(WideWidth, WideHeight);
        await AccessibilityCheck.AssertNoViolationsAsync(tab.Page);
        await RealBackgroundContrast.AssertAaAsync(tab.Page);
        await tab.Page.SetViewportSizeAsync(PhoneWidth, PhoneHeight);
        var overflow = await tab.Page.EvaluateAsync<int>(Overflow);
        Assert.True(overflow <= 0, $"The page is {overflow} px wider than the phone.");
        await AccessibilityCheck.AssertNoViolationsAsync(tab.Page);

        await Expect(tab.Page.GetByLabel("Nova senha", new() { Exact = true })).ToBeFocusedAsync();
        await tab.Page.Keyboard.TypeAsync(chosen);
        await tab.Page.Keyboard.PressAsync("Tab");
        await Expect(tab.Page.GetByLabel("Repita a nova senha")).ToBeFocusedAsync();
        await tab.Page.Keyboard.TypeAsync(chosen);
        await tab.Page.Keyboard.PressAsync("Enter");

        await Expect(tab.Page.GetByText("Senha definida, e o link deixou de valer.")).ToBeVisibleAsync();
        Assert.DoesNotContain("codigo", tab.Page.Url, StringComparison.Ordinal);
        await using var entered = await NoticePages.EnterAsync(browser, people.Host, name, chosen);
    }

    private async Task<(string Name, long Id)> NewPersonAsync()
    {
        var name = Made("repor");
        return (name, await people.Host.AddPersonAsync(name, PersonFunctions.Audit, TestContext.Current.CancellationToken));
    }
}
