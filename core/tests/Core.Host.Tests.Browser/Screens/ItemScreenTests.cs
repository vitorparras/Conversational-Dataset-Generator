using System.Text.RegularExpressions;
using Core.Host.Screens;
using Core.Host.Tests.Browser.Accessibility;
using Core.Host.Tests.Browser.Fixtures;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Core.Host.Tests.Browser.Screens;

/// <summary>
/// The screen of an item of the stock in a real Chromium, over the host with the real gates, the real route and the desk the root registers: the facts come without the text, the
/// pseudonymized text comes only after the button, which takes the focus to it, and both pages have no violation of WCAG 2.1 A and AA, in the light and in the dark, on 1280 px and on the width of a phone.
/// </summary>
[Trait("Category", "Browser")]
public sealed class ItemScreenTests(BrowserFixture browser, ReversalHostFixture reversal) : IClassFixture<ReversalHostFixture>
{
    [Fact]
    public async Task ItemShowsTheTextOnlyAfterTheButton()
    {
        var (item, marker) = await reversal.Case.ItemAsync();
        await using var tab = await EmptyingPages.OpenAsync(browser, reversal.Host, reversal.Host.Curator, $"/acervo/itens/{item}");
        await Expect(tab.Page.GetByRole(AriaRole.Heading, new() { Name = $"Item {item}", Level = 1 })).ToBeVisibleAsync();

        Assert.DoesNotContain(marker, await tab.Page.ContentAsync(), StringComparison.Ordinal);
        await tab.Page.GetByRole(AriaRole.Button, new() { Name = "Abrir o texto" }).ClickAsync();

        await Expect(tab.Page).ToHaveURLAsync(new Regex($"/acervo/itens/{item}#{ItemScreen.TextAnchor}$", RegexOptions.None, TimeSpan.FromSeconds(1)));
        await Expect(tab.Page.Locator("blockquote.sample__text")).ToHaveTextAsync($"zqx {marker} zqx");
        await Expect(tab.Page.GetByText(ItemScreen.ReadDone)).ToBeVisibleAsync();
        await Expect(tab.Page.Locator($"#{ItemScreen.TextAnchor}")).ToBeFocusedAsync();
        Assert.DoesNotContain("zqx-bruto", await tab.Page.ContentAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ItemPassesTheAccessibilityCheckAtBothSizes()
    {
        var (item, _) = await reversal.Case.ItemAsync();
        await using var tab = await EmptyingPages.OpenAsync(browser, reversal.Host, reversal.Host.Curator, $"/acervo/itens/{item}");
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Light, "item-fatos");
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Dark, "item-fatos");

        await tab.Page.GetByRole(AriaRole.Button, new() { Name = "Abrir o texto" }).ClickAsync();
        await Expect(tab.Page.Locator("blockquote.sample__text")).ToBeVisibleAsync();
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Light, "item-texto");
        await ScreenAccessibility.AssertAccessibleAsync(tab.Page, MediaMode.Dark, "item-texto");
    }
}
