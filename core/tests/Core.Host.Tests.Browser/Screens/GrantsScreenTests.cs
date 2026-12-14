using System.Globalization;
using System.Text.RegularExpressions;
using Core.Host.Tests.Browser.Accessibility;
using Core.Host.Tests.Browser.Fixtures;
using Microsoft.Playwright;
using static Core.Host.Tests.Browser.Fixtures.GrantCase;
using static Microsoft.Playwright.Assertions;

namespace Core.Host.Tests.Browser.Screens;

/// <summary>
/// The screens of the grants (#601) in a real Chromium, over the host with the real gates and the real route: the list marks the grant that ends within the lead in words and sign, the one
/// that ends first at the top, and shows no purpose of a grant; a grant is made with the keyboard alone, and the form and its answer have no violation of WCAG 2.1 A and AA; a revocation
/// asks for confirmation on a page of its own, which opens with no focus moved to its question; and the list stacks at the width of a phone without scrolling sideways.
/// </summary>
[Trait("Category", "Browser")]
public sealed class GrantsScreenTests(BrowserFixture browser, GrantHostFixture grants) : IClassFixture<GrantHostFixture>
{
    private const string Route = "/concessoes";
    private const string Rows = "[aria-labelledby=concessoes-legenda] tbody tr";
    private const string Overflow = "() => document.documentElement.scrollWidth - document.documentElement.clientWidth";
    private const string FocusedId = "() => document.activeElement.id";

    // The outline of the field itself, from a rule every browser applies, not from a part of the field that only one engine draws.
    private const string OutlineIsSeen = "field => { const s = getComputedStyle(field); return s.outlineStyle !== 'none' && parseFloat(s.outlineWidth) > 0; }";
    private const int PhoneWidth = 390;
    private const int PhoneHeight = 844;

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(1);

    [Fact]
    public async Task GrantsListMarksWhatEndsSoonWithoutContent()
    {
        await using var tab = await OpenAsync(Route);

        var first = tab.Page.Locator(Rows).First;
        await Expect(first.Locator("th[scope=row]")).ToHaveTextAsync(EndsSoon);
        await Expect(first.Locator(".mark--waiting")).ToContainTextAsync("Vence em breve");
        await Expect(tab.Page.Locator(".status")).ToContainTextAsync($"1 vence em até {NoticeLeadDays} dias");
        await Expect(RowOf(tab, Expired).Locator(".mark--hidden")).ToContainTextAsync("Vencida");
        await Expect(RowOf(tab, Revoked).Locator(".mark--bad")).ToContainTextAsync("Revogada em");
        await Expect(RowOf(tab, Expired).GetByRole(AriaRole.Link)).ToHaveCountAsync(0);
        await Expect(tab.Page.Locator(Rows).Filter(new() { HasText = grants.Host.Curator })).ToHaveCountAsync(0);
        Assert.DoesNotContain(Purpose, await tab.Page.ContentAsync(), StringComparison.Ordinal);
        await AccessibilityCheck.AssertNoViolationsAsync(tab.Page);
        await RealBackgroundContrast.AssertAaAsync(tab.Page);
    }

    [Fact]
    public async Task GrantIsMadeByKeyboardAndPassesTheAccessibilityCheck()
    {
        await using var tab = await OpenAsync($"{Route}/nova");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var last = Enumerable.Range(1, MaximumDays).Select(today.AddDays).First(day => day.Day == day.Month);
        await AccessibilityCheck.AssertNoViolationsAsync(tab.Page);
        var keyboard = tab.Page.Keyboard;

        Assert.Equal("nova-pessoa", await tab.Page.EvaluateAsync<string>(FocusedId));
        await keyboard.TypeAsync(Newcomer);
        await keyboard.PressAsync("Tab");
        await keyboard.TypeAsync("Ano");
        await Expect(tab.Page.Locator("#nova-funcao")).ToHaveValueAsync("Anotação");
        await keyboard.PressAsync("Tab");
        Assert.Equal("nova-ate", await tab.Page.EvaluateAsync<string>(FocusedId));
        Assert.True(await tab.Page.Locator("#nova-ate").EvaluateAsync<bool>(OutlineIsSeen));

        // The order of the segments of a date follows the language of the browser itself, which the tab does not set: a day whose number is the one of its month reads the
        // same in day, month and year and in month, day and year. Each segment passes on once its digits are typed; after the year, one Tab reaches the button of the
        // calendar, still inside the field, and the next one the purpose.
        await keyboard.TypeAsync(last.ToString("ddMMyyyy", CultureInfo.InvariantCulture));
        await Expect(tab.Page.Locator("#nova-ate")).ToHaveValueAsync(last.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        await keyboard.PressAsync("Tab");
        Assert.Equal("nova-ate", await tab.Page.EvaluateAsync<string>(FocusedId));
        Assert.True(await tab.Page.Locator("#nova-ate").EvaluateAsync<bool>(OutlineIsSeen));
        await keyboard.PressAsync("Tab");
        Assert.Equal("nova-finalidade", await tab.Page.EvaluateAsync<string>(FocusedId));
        await keyboard.TypeAsync("zqx-finalidade: o teste do teclado");
        await keyboard.PressAsync("Tab");
        await keyboard.TypeAsync("zqx-termo/2");
        await keyboard.PressAsync("Enter");

        await Expect(tab.Page).ToHaveURLAsync(new Regex(@"/concessoes\?concedida=\d+$", RegexOptions.None, Patience));
        await Expect(tab.Page.Locator(".notice--success")).ToContainTextAsync(
            $"Registrado: {Newcomer} pode trabalhar em {Domain} como Anotação até {last.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}.");
        await AccessibilityCheck.AssertNoViolationsAsync(tab.Page);
    }

    [Fact]
    public async Task RevocationAsksConfirmationOnItsOwnPage()
    {
        await using var tab = await OpenAsync(Route);

        await tab.Page.GetByRole(AriaRole.Link, new() { Name = $"Revogar o acesso de {ToRevoke}" }).ClickAsync();

        await Expect(tab.Page).ToHaveURLAsync(new Regex(@"/concessoes/\d+/revogar$", RegexOptions.None, Patience));
        await Expect(tab.Page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToHaveTextAsync($"Revogar o acesso de {ToRevoke} a {Domain}?");
        await Expect(tab.Page.Locator("table")).ToHaveCountAsync(0);
        await AccessibilityCheck.AssertNoViolationsAsync(tab.Page);
        // Read after the check, long after the load: no focus was moved, the title included.
        Assert.Equal("BODY", await tab.Page.EvaluateAsync<string>("() => document.activeElement.tagName"));

        await tab.Page.GetByRole(AriaRole.Button, new() { Name = "Revogar" }).ClickAsync();

        await Expect(tab.Page.Locator(".notice--success")).ToContainTextAsync($"Registrado: {ToRevoke} não alcança mais {Domain}. Nenhuma sessão estava aberta.");
        _ = await tab.Page.GotoAsync(Route);
        await Expect(RowOf(tab, ToRevoke).Locator(".mark--bad")).ToContainTextAsync("Revogada em");
    }

    [Fact]
    public async Task GrantsListStacksAtThePhoneSize()
    {
        await using var tab = await OpenAsync(Route);
        await tab.Page.SetViewportSizeAsync(PhoneWidth, PhoneHeight);
        _ = await tab.Page.GotoAsync(Route);

        var overflow = await tab.Page.EvaluateAsync<int>(Overflow);
        var display = await tab.Page.Locator($"{Rows} td").First.EvaluateAsync<string>("cell => getComputedStyle(cell).display");

        Assert.True(overflow <= 0, $"The page is {overflow} px wider than the phone.");
        Assert.NotEqual("table-cell", display);
        await AccessibilityCheck.AssertNoViolationsAsync(tab.Page);
        await ModeCapture.SaveAsync(tab.Page, "celular", "concessoes");
    }

    private static ILocator RowOf(BrowserTab tab, string person) => tab.Page.Locator(Rows).Filter(new() { Has = tab.Page.Locator("th[scope=row]", new() { HasText = person }) });

    private async Task<BrowserTab> OpenAsync(string path)
    {
        var tab = await ScreenSession.SignedInAsync(browser, grants.Host, grants.Host.Curator);
        try
        {
            _ = await tab.Page.GotoAsync(path);
            await Expect(tab.Page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToBeVisibleAsync();
            return tab;
        }
        catch
        {
            await tab.DisposeAsync();
            throw;
        }
    }
}
