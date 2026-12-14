using System.Text.RegularExpressions;
using Core.Host.Tests.Browser.Fixtures;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Core.Host.Tests.Browser.Screens;

/// <summary>
/// What the tests of the notices (issue 595) share: the ways into the list and the screen of the domains, the act that sets a password again, the change of the own password it asks
/// for first, and the words the screens say.
/// </summary>
internal static class NoticePages
{
    public const string List = "/avisos";
    public const string DomainsRoute = "/dominios";
    public const string Missing = "/zqx-nao-existe-5950";
    public const string Rows = "[aria-labelledby=avisos-titulo] tbody tr";
    public const string Overflow = "() => document.documentElement.scrollWidth - document.documentElement.clientWidth";
    public const string FocusedId = "() => document.activeElement === document.body ? 'body' : (document.activeElement.id || document.activeElement.className)";
    public const string FocusIsSeen =
        "() => { const s = getComputedStyle(document.activeElement); return document.activeElement.matches(':focus-visible') && s.outlineStyle !== 'none' && parseFloat(s.outlineWidth) > 0; }";
    public const int PhoneWidth = 390;
    public const int PhoneHeight = 844;
    public const int StatusNotFound = 404;
    public const string ResetWords = "Sua senha foi reposta por quem administra o sistema. ";
    public const string SuspendedWords =
        "A escrita nos domínios foi suspensa porque a cadeia de custódia não conferiu na última verificação. A leitura continua.";
    public const string SuspendedBanner = "Escrita suspensa A última verificação da cadeia não conferiu; a leitura continua.";

    /// <summary>The list of the notices, open for the person who entered.</summary>
    public static Task<BrowserTab> OpenListAsync(BrowserFixture browser, ScreenHost host, string name) =>
        OpenAsync(browser, host, name, List, "Avisos");

    /// <summary>The screen of the domains, open for the person who entered.</summary>
    public static Task<BrowserTab> OpenDomainsAsync(BrowserFixture browser, ScreenHost host, string name) =>
        OpenAsync(browser, host, name, DomainsRoute, "Domínios");

    /// <summary>Enters with the name and the password given, in a context of its own, as the person does after a password set again.</summary>
    public static async Task<BrowserTab> EnterAsync(BrowserFixture browser, ScreenHost host, string name, string password)
    {
        var tab = await browser.OpenAtAsync(host.Address, "/entrada");
        try
        {
            await tab.Page.Locator("#entrada-nome").FillAsync(name);
            await tab.Page.Locator("#entrada-senha").FillAsync(password);
            await tab.Page.Locator("#entrar").ClickAsync();
            await Expect(tab.Page.Locator("#sair")).ToBeVisibleAsync();
            return tab;
        }
        catch
        {
            await tab.DisposeAsync();
            throw;
        }
    }

    /// <summary>Resets the password of the person on the page of the reset, in the session of the tab, which must be one of an administrator, and answers the link handed over.</summary>
    public static async Task<string> ResetPasswordAsync(BrowserTab administrator, long personId)
    {
        _ = await administrator.Page.GotoAsync($"/pessoas/{personId}/reposicao");
        await administrator.Page.GetByRole(AriaRole.Button, new() { NameRegex = new Regex("^Repor e ", RegexOptions.None, TimeSpan.FromSeconds(1)) }).ClickAsync();
        var link = administrator.Page.GetByLabel(new Regex("^Link para .+ definir a senha$", RegexOptions.None, TimeSpan.FromSeconds(1)));
        await Expect(link).ToBeVisibleAsync();
        return await link.InputValueAsync();
    }

    /// <summary>
    /// Opens the link in a context of its own, with no session, as the person does. The link names the host and the port of the host; the scheme is the one the host of the test
    /// declares to the pages while it serves plain HTTP, so the page is opened at the address of the host.
    /// </summary>
    public static Task<BrowserTab> OpenLinkAsync(BrowserFixture browser, ScreenHost host, string link)
    {
        var address = new Uri(link);
        Assert.Equal((host.Address.Host, host.Address.Port, "/senha/definir"), (address.Host, address.Port, address.AbsolutePath));
        return browser.OpenAtAsync(host.Address, address.PathAndQuery);
    }

    /// <summary>Opens the link as <see cref="OpenLinkAsync"/> does and defines the password given.</summary>
    public static async Task DefineByLinkAsync(BrowserFixture browser, ScreenHost host, string link, string password)
    {
        await using var tab = await OpenLinkAsync(browser, host, link);
        await tab.Page.GetByLabel("Senha nova", new() { Exact = true }).FillAsync(password);
        await tab.Page.GetByLabel("Repita a senha nova").FillAsync(password);
        await tab.Page.GetByRole(AriaRole.Button, new() { Name = "Definir a senha" }).ClickAsync();
        await Expect(tab.Page.GetByText("a senha nova vale a partir de agora, e este link não vale mais.")).ToBeVisibleAsync();
    }

    /// <summary>The change of the password another person set, on the page the entry leads to, which then leads to the own account.</summary>
    public static async Task ChangeFirstAsync(BrowserTab tab, string current, string replacement)
    {
        await Expect(tab.Page).ToHaveURLAsync(new Regex("/minha-conta/senha$", RegexOptions.None, TimeSpan.FromSeconds(1)));
        await PasswordScreenTests.FillAsync(tab.Page, current, replacement);
        await tab.Page.Locator("#trocar-senha").ClickAsync();
        await Expect(tab.Page).ToHaveURLAsync(new Regex("/minha-conta$", RegexOptions.None, TimeSpan.FromSeconds(1)));
    }

    /// <summary>The words a row of the list says of its notice, without the button.</summary>
    public static ILocator WordsOfRows(IPage page) => page.Locator($"{Rows} th[scope=row]");

    private static async Task<BrowserTab> OpenAsync(BrowserFixture browser, ScreenHost host, string name, string route, string title)
    {
        var tab = await ScreenSession.SignedInAsync(browser, host, name);
        try
        {
            _ = await tab.Page.GotoAsync(route);
            await Expect(tab.Page.GetByRole(AriaRole.Heading, new() { Name = title, Level = 1 })).ToBeVisibleAsync();
            return tab;
        }
        catch
        {
            await tab.DisposeAsync();
            throw;
        }
    }
}
