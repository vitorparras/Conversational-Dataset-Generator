using System.Text.RegularExpressions;
using Core.Host.Tests.Browser.Accessibility;
using Core.Host.Tests.Browser.Fixtures;
using Core.Host.Tests.Browser.Trial;
using Core.Platform.Sessions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Core.Host.Tests.Browser.Screens;

/// <summary>
/// A session that expires while a page is open (#493, decision 0051), in a real Chromium over the real gate and the real entry: the swap of a region leads to the entry, which says the
/// session expired, and the entry leads back to the page the swap asked for; the notice is a status that is announced, with no violation of WCAG 2.1 A and AA in the light and in the dark.
/// </summary>
[Trait("Category", "Browser")]
public sealed class SessionExpiryTests(BrowserFixture browser, EntryHostFixture entry) : IClassFixture<EntryHostFixture>
{
    private const string Expired = "Sua sessão venceu. Entre de novo para voltar aonde estava.";
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(1);

    [Fact]
    public async Task ExpiredSwapLeadsToEntryAndBackToTheSamePage()
    {
        await using var tab = await ScreenSession.SignedInAsync(browser, entry.Host.Host, entry.Host.Name);
        _ = await tab.Page.GotoAsync(TrialRoutes.Trial);
        await ExpireAsync(tab.Page);

        await tab.Page.Locator("#acionar").ClickAsync();
        await Expect(tab.Page).ToHaveURLAsync(new Regex(@"/entrada\?volta=%2Fensaio%2Fatalho$", RegexOptions.None, Wait));
        await Expect(tab.Page.GetByRole(AriaRole.Status).Filter(new() { HasText = Expired })).ToBeVisibleAsync();
        await tab.Page.Locator("#entrada-nome").FillAsync(entry.Host.Name);
        await tab.Page.Locator("#entrada-senha").FillAsync(entry.Host.Password);
        await tab.Page.Locator("#entrar").ClickAsync();

        await Expect(tab.Page).ToHaveURLAsync(new Regex("/ensaio/atalho$", RegexOptions.None, Wait));
        await Expect(tab.Page.Locator("[data-status]")).ToHaveTextAsync(TrialRoutes.ShortcutMessage);
        await Expect(tab.Page.Locator("#sair")).ToBeVisibleAsync();
    }

    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task ExpiryNoticeIsAnnouncedAndPassesTheAccessibilityCheck(string name)
    {
        var mode = MediaMode.Named(name);
        await using var tab = await ScreenSession.SignedInAsync(browser, entry.Host.Host, entry.Host.Name);
        await ExpireAsync(tab.Page);

        _ = await tab.Page.GotoAsync(TrialRoutes.Trial);
        await mode.ApplyAsync(tab.Page);

        await Expect(tab.Page.GetByRole(AriaRole.Status).Filter(new() { HasText = Expired })).ToHaveCountAsync(1);
        await Expect(tab.Page.Locator("#entrada-nome")).ToBeFocusedAsync();
        await AccessibilityCheck.AssertNoViolationsAsync(tab.Page);
        await ModeCapture.SaveAsync(tab.Page, mode, "entrada-sessao-vencida");
    }

    /// <summary>Ends on the server the session the page holds, as its time running out would, and leaves the cookie in the browser.</summary>
    private async Task ExpireAsync(IPage page)
    {
        var cookie = (await page.Context.CookiesAsync()).Single(each => each.Name == "__Host-sessao");
        entry.Host.Host.Services.GetRequiredService<SessionStore>().Close(cookie.Value);
    }
}
