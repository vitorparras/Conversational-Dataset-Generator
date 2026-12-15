using Core.Host.Tests.Browser.Accessibility;
using Core.Host.Tests.Browser.Fixtures;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Core.Host.Tests.Browser.Screens;

/// <summary>
/// The screen of the stock (issue 611) in a real Chromium, over the host with the real gates and the real route: at the width of a phone each item is a block with the header of each cell,
/// nothing scrolls sideways, and the screen has no violation of WCAG 2.1 A and AA, with the contrast measured over the real background.
/// </summary>
[Trait("Category", "Browser")]
public sealed class CollectionScreenTests(BrowserFixture browser, CollectionHostFixture collection) : IClassFixture<CollectionHostFixture>
{
    private const string Route = "/acervo";
    private const string Rows = "[aria-labelledby=itens-titulo] tbody tr";
    private const string Overflow = "() => document.documentElement.scrollWidth - document.documentElement.clientWidth";

    [Fact]
    public async Task CollectionStacksAtThePhoneSizeAndPassesTheAccessibilityCheck()
    {
        await using var tab = await ScreenSession.SignedInAsync(browser, collection.Host, collection.Host.Curator);
        await tab.Page.SetViewportSizeAsync(390, 844);
        _ = await tab.Page.GotoAsync(Route);
        await Expect(tab.Page.GetByRole(AriaRole.Heading, new() { Name = $"Acervo de {CollectionCase.Granted}", Level = 1 })).ToBeVisibleAsync();

        var overflow = await tab.Page.EvaluateAsync<int>(Overflow);
        var labels = await tab.Page.Locator(Rows).First.Locator(":scope > *").EvaluateAllAsync<string[]>("(cells) => cells.map((cell) => getComputedStyle(cell, '::before').content)");

        Assert.Equal(["Item 51", "Item 50", "Item 49"], (await tab.Page.Locator($"{Rows} th[scope=row]").AllInnerTextsAsync()).Take(3));
        Assert.Equal(["\"Item\"", "\"Lote\"", "\"Condição\"", "\"Forma\"", "\"Entrada\"", "\"Anotação\""], labels);
        Assert.Equal("block", await tab.Page.Locator(Rows).First.EvaluateAsync<string>("(row) => getComputedStyle(row).display"));
        Assert.True(overflow <= 0, $"The page is {overflow} px wider than the phone.");
        await AccessibilityCheck.AssertNoViolationsAsync(tab.Page);
        await RealBackgroundContrast.AssertAaAsync(tab.Page);
        await ModeCapture.SaveAsync(tab.Page, "celular", "acervo");

        // On a phone the header scrolls away with the page instead of covering the rows.
        await tab.Page.EvaluateAsync("() => window.scrollTo(0, document.body.scrollHeight)");
        Assert.True(await tab.Page.Locator("header.header").EvaluateAsync<double>("(header) => header.getBoundingClientRect().bottom") <= 0);
    }

    // Issue 1281: the pager follows fifty rows of two links each; the link that skips them is the first stop after the filter, and the next stop after it is in the pager.
    [Fact]
    public async Task PagerIsReachedByTheKeyboardWithoutGoingThroughTheRows()
    {
        await using var tab = await ScreenSession.SignedInAsync(browser, collection.Host, collection.Host.Curator);
        _ = await tab.Page.GotoAsync(Route);
        await Expect(tab.Page.Locator("p.status")).ToHaveTextAsync($"{CollectionCase.Listed} itens em 1 lote");

        await tab.Page.Locator("#filtro summary").FocusAsync();
        await tab.Page.Keyboard.PressAsync("Tab");
        await Expect(tab.Page.GetByRole(AriaRole.Link, new() { Name = "Ir para as páginas" })).ToBeFocusedAsync();
        await tab.Page.Keyboard.PressAsync("Enter");
        await tab.Page.Keyboard.PressAsync("Tab");

        await Expect(tab.Page.GetByRole(AriaRole.Link, new() { Name = "Próxima" })).ToBeFocusedAsync();
    }
}
