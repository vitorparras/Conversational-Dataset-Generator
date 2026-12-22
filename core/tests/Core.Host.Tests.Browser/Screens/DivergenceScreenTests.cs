using System.Globalization;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Tests.Browser.Accessibility;
using Core.Host.Tests.Browser.Fixtures;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Core.Host.Tests.Browser.Screens;

/// <summary>
/// The resolution of a divergence in a real Chromium, over the host with the real gates and the real routes: the keyboard alone goes from the queue to the decision recorded, passing by the
/// text, and the two screens have no violation of WCAG 2.1 A and AA in both modes, on the desktop and on the width of a phone.
/// </summary>
[Trait("Category", "Browser")]
public sealed class DivergenceScreenTests(BrowserFixture browser, ReversalHostFixture reversal) : IClassFixture<ReversalHostFixture>
{
    private const string Focused = "() => document.activeElement.id || document.activeElement.name || document.activeElement.getAttribute('href') || ''";

    /// <summary>More stops than any page of these has, so that a control the keyboard does not reach ends the walk.</summary>
    private const int Stops = 60;

    [Fact]
    public async Task ResolutionIsMadeByKeyboard()
    {
        var (item, divergence) = await reversal.Case.DivergedAsync();
        await using var tab = await EmptyingPages.OpenAsync(browser, reversal.Host, reversal.Case.Arbiter, ScreenPaths.Divergences);
        var page = tab.Page;

        await WalkToAsync(page, ScreenPaths.DivergenceOf(divergence));
        await page.Keyboard.PressAsync("Enter");
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = Named(item), Level = 1 })).ToBeVisibleAsync();

        await WalkToAsync(page, "abrir-bloco");
        await page.Keyboard.PressAsync("Enter");
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Bloco 1 de 1", Level = 2 })).ToBeFocusedAsync();
        await Expect(page.Locator("blockquote")).ToContainTextAsync("zqx-um zqx-dois");

        await WalkToAsync(page, DivergenceScreen.DecisionField);
        await page.Keyboard.PressAsync("Space");
        await page.Keyboard.PressAsync("ArrowDown");
        await Expect(page.GetByRole(AriaRole.Radio, new() { Name = "Leitura 2" })).ToBeCheckedAsync();
        await WalkToAsync(page, DivergenceScreen.MotiveField);
        await page.Keyboard.PressAsync("A");
        await Expect(page.GetByLabel("Motivo")).ToHaveValueAsync("nao-cabe");
        await WalkToAsync(page, "gravar-decisao");
        await page.Keyboard.PressAsync("Enter");

        await Expect(page.GetByText(DivergencesScreen.RecordedNote)).ToBeVisibleAsync();
        await Expect(page.GetByRole(AriaRole.Link, new() { Name = Named(item), Exact = true })).ToHaveCountAsync(0);
    }

    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task QueueAndDecisionAreAccessible(string named)
    {
        var mode = MediaMode.Named(named);
        var (_, divergence) = await reversal.Case.DivergedAsync();
        await using var tab = await EmptyingPages.OpenAsync(browser, reversal.Host, reversal.Case.Arbiter, ScreenPaths.Divergences);
        var page = tab.Page;
        await AssertAccessibleAsync(page, mode, "arbitragem-fila");

        _ = await page.GotoAsync(ScreenPaths.DivergenceOf(divergence));
        await page.Locator("#abrir-bloco").ClickAsync();
        await Expect(page.Locator("blockquote")).ToBeVisibleAsync();
        await AssertAccessibleAsync(page, mode, "arbitragem-decisao");

        await page.Locator("#gravar-decisao").ClickAsync();
        await Expect(page.GetByText(DivergenceScreen.DecisionMissing)).ToBeVisibleAsync();
        await AssertAccessibleAsync(page, mode, "arbitragem-recusa");
    }

    private static string Named(long item) => string.Create(CultureInfo.InvariantCulture, $"Item {item}");

    /// <summary>Presses the tab key until the focus is on the control with the identifier, the name or the address given, and shows itself there.</summary>
    private static async Task WalkToAsync(IPage page, string control)
    {
        var reached = new List<string>();
        while (reached.Count < Stops && reached.LastOrDefault() != control)
        {
            await page.Keyboard.PressAsync("Tab");
            reached.Add(await page.EvaluateAsync<string>(Focused));
        }

        Assert.Equal(control, reached[^1]);
        Assert.True(await page.EvaluateAsync<bool>(EmptyingPages.FocusIsSeen), $"The focus on {control} is not seen.");
    }

    private static async Task AssertAccessibleAsync(IPage page, MediaMode mode, string capture)
    {
        await ScreenAccessibility.AssertAccessibleAsync(page, mode, capture);
        await ModeCapture.SaveAsync(page, $"{mode.Slug}-celular", capture);
    }
}
