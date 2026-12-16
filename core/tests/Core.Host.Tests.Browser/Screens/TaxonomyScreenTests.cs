using Core.Host.Tests.Browser.Accessibility;
using Core.Host.Tests.Browser.Fixtures;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Core.Host.Tests.Browser.Screens;

/// <summary>
/// The screen of the taxonomy (K3 of #613) in a real Chromium, over the host with the real gates and the real route: the navigation leads to the categories and
/// what each includes and excludes opens, both by the keyboard, at the width of a phone each term sits above what it says and nothing scrolls sideways, and the screen has no violation
/// of WCAG 2.1 A and AA, with the contrast measured over the real background.
/// </summary>
[Trait("Category", "Browser")]
public sealed class TaxonomyScreenTests(BrowserFixture browser, TaxonomyHostFixture fixture) : IClassFixture<TaxonomyHostFixture>
{
    private const string Route = "/taxonomia";
    private const string Overflow = "() => document.documentElement.scrollWidth - document.documentElement.clientWidth";

    [Fact]
    public async Task TaxonomyIsReadByKeyboardAndPassesTheAccessibilityCheck()
    {
        await using var tab = await ScreenSession.SignedInAsync(browser, fixture.Host, TaxonomyCase.Annotator);
        await tab.Page.SetViewportSizeAsync(1366, 768);
        _ = await tab.Page.GotoAsync(Route);
        await Expect(tab.Page.GetByRole(AriaRole.Heading, new() { Name = $"Taxonomia de {TaxonomyCase.Granted}", Level = 1 })).ToBeVisibleAsync();
        var example = tab.Page.GetByText("exemplo sintético zqx um");
        await Expect(example).ToBeHiddenAsync();

        await tab.Page.Locator("#content").FocusAsync();
        await tab.Page.Keyboard.PressAsync("Tab");
        await Expect(tab.Page.GetByRole(AriaRole.Navigation, new() { Name = "Seções da taxonomia" }).GetByRole(AriaRole.Link, new() { Name = "Categorias" })).ToBeFocusedAsync();
        await tab.Page.Keyboard.PressAsync("Enter");
        await tab.Page.Keyboard.PressAsync("Tab");
        await Expect(tab.Page.Locator("summary", new() { HasText = "O que inclui e o que não inclui" })).ToBeFocusedAsync();
        await tab.Page.Keyboard.PressAsync("Enter");

        await Expect(example).ToBeVisibleAsync();
        await AccessibilityCheck.AssertNoViolationsAsync(tab.Page);
        await RealBackgroundContrast.AssertAaAsync(tab.Page);
        await ModeCapture.SaveAsync(tab.Page, "1366", "taxonomia");
    }

    [Fact]
    public async Task TaxonomyStacksAtThePhoneSize()
    {
        await using var tab = await ScreenSession.SignedInAsync(browser, fixture.Host, TaxonomyCase.Annotator);
        await tab.Page.SetViewportSizeAsync(390, 844);
        _ = await tab.Page.GotoAsync(Route);
        await Expect(tab.Page.GetByRole(AriaRole.Heading, new() { Name = $"Taxonomia de {TaxonomyCase.Granted}", Level = 1 })).ToBeVisibleAsync();
        var first = tab.Page.Locator("[aria-labelledby=categorias-titulo] .facts__item").First;

        var overflow = await tab.Page.EvaluateAsync<int>(Overflow);
        var termBottom = await first.Locator(":scope > dt").EvaluateAsync<double>("(term) => term.getBoundingClientRect().bottom");
        var definitionTop = await first.Locator(":scope > dd").EvaluateAsync<double>("(definition) => definition.getBoundingClientRect().top");

        Assert.True(definitionTop >= termBottom, $"The definition starts at {definitionTop} px, beside the term that ends at {termBottom} px.");
        Assert.True(overflow <= 0, $"The page is {overflow} px wider than the phone.");
        await AccessibilityCheck.AssertNoViolationsAsync(tab.Page);
        await RealBackgroundContrast.AssertAaAsync(tab.Page);
        await ModeCapture.SaveAsync(tab.Page, "celular", "taxonomia");
    }
}
