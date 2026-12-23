using Core.Host.Tests.Browser.Accessibility;
using Core.Host.Tests.Browser.Fixtures;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Core.Host.Tests.Browser.Screens;

/// <summary>
/// The screens of the agreement in a real Chromium: no violation of WCAG 2.2 A and AA on the width of a phone and of a desk, with the contrast measured over the real background and nothing
/// scrolling sideways.
/// </summary>
[Trait("Category", "Browser")]
public sealed class MeasurementScreenTests(BrowserFixture browser, MeasurementHostFixture fixture) : IClassFixture<MeasurementHostFixture>
{
    private const string Overflow = "() => document.documentElement.scrollWidth - document.documentElement.clientWidth";

    public static TheoryData<string, int, int, string> EveryScreenAtBothSizes()
    {
        var data = new TheoryData<string, int, int, string>();
        foreach (var slug in MeasurementPieceCase.Screens.Keys)
        {
            data.Add(slug, 390, 844, "celular");
            data.Add(slug, 1366, 768, "1366");
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(EveryScreenAtBothSizes))]
    public async Task MeasurementPassesTheAccessibilityCheckAtBothSizes(string slug, int width, int height, string size)
    {
        await using var tab = await ScreenSession.SignedInAsync(browser, fixture.Host, fixture.Host.Auditor);
        await tab.Page.SetViewportSizeAsync(width, height);
        _ = await tab.Page.GotoAsync(MeasurementPieceCase.AddressOf(slug));
        await Expect(tab.Page.GetByRole(AriaRole.Table).First).ToBeVisibleAsync();

        // What is folded away is checked open.
        await tab.Page.EvaluateAsync("() => document.querySelectorAll('details.more').forEach(more => more.open = true)");
        var overflow = await tab.Page.EvaluateAsync<int>(Overflow);

        Assert.True(overflow <= 0, $"The page is {overflow} px wider than {width} px.");
        await AccessibilityCheck.AssertNoViolationsAsync(tab.Page);
        await RealBackgroundContrast.AssertAaAsync(tab.Page);
        await ModeCapture.SaveAsync(tab.Page, size, $"concordancia-{slug}");
    }

    [Fact]
    public async Task ActionsOfTheMeasurementStandOnOneLineOnTheDesk()
    {
        await using var tab = await ScreenSession.SignedInAsync(browser, fixture.Host, fixture.Host.Auditor);
        await tab.Page.SetViewportSizeAsync(1366, 768);
        _ = await tab.Page.GotoAsync(MeasurementPieceCase.AddressOf("resumo"));
        await Expect(tab.Page.GetByRole(AriaRole.Link, new() { Name = "Anteriores", Exact = true })).ToBeVisibleAsync();

        var lines = await tab.Page.Locator(".actions .button").EvaluateAllAsync<double[]>("found => [...new Set(found.map(one => one.getBoundingClientRect().top))]");

        Assert.Single(lines);
    }
}
