using Core.Host.Tests.Browser.Accessibility;
using Core.Host.Tests.Browser.Fixtures;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Core.Host.Tests.Browser.Screens;

/// <summary>
/// The screen of the progress in a real Chromium, over the host with the real gates and the real route: the counts of the items with one too small to show, the batches never cut, and no violation of WCAG 2.1 A
/// and AA on the width of a phone and of a desk, with the contrast measured over the real background and nothing scrolling sideways.
/// </summary>
[Trait("Category", "Browser")]
public sealed class ProgressScreenTests(BrowserFixture browser, ProgressHostFixture fixture) : IClassFixture<ProgressHostFixture>
{
    private const string Route = "/andamento";
    private const string Overflow = "() => document.documentElement.scrollWidth - document.documentElement.clientWidth";

    [Theory]
    [InlineData(390, 844, "celular")]
    [InlineData(1366, 768, "1366")]
    public async Task ProgressPassesTheAccessibilityCheckAtBothSizes(int width, int height, string slug)
    {
        await using var tab = await ScreenSession.SignedInAsync(browser, fixture.Host, ProgressCase.Evaluator);
        await tab.Page.SetViewportSizeAsync(width, height);
        _ = await tab.Page.GotoAsync(Route);
        await Expect(tab.Page.GetByRole(AriaRole.Heading, new() { Name = $"Andamento de {ProgressCase.Granted}", Level = 1 })).ToBeVisibleAsync();

        var overflow = await tab.Page.EvaluateAsync<int>(Overflow);

        var items = tab.Page.GetByRole(AriaRole.Table, new() { Name = "Itens por condição, só números" });
        await Expect(items).ToContainTextAsync("Com texto");
        await Expect(items).ToContainTextAsync("Escondido para não revelar poucos itens");
        await Expect(tab.Page.GetByRole(AriaRole.Table, new() { Name = "Lotes por estado, só números" })).Not.ToContainTextAsync("Escondido para não revelar poucos itens");
        Assert.True(overflow <= 0, $"The page is {overflow} px wider than {width} px.");
        await AccessibilityCheck.AssertNoViolationsAsync(tab.Page);
        await RealBackgroundContrast.AssertAaAsync(tab.Page);
        await ModeCapture.SaveAsync(tab.Page, slug, "andamento");
    }
}
