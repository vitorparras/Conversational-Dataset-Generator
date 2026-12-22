using Core.Host.Tests.Browser.Accessibility;
using Core.Host.Tests.Browser.Fixtures;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Core.Host.Tests.Browser.Screens;

/// <summary>
/// The screen of the opinion in a real Chromium, in each of its states: no violation of WCAG 2.2 A and AA on the width of a phone and of a desk, with the contrast measured over the real background
/// and nothing scrolling sideways.
/// </summary>
[Trait("Category", "Browser")]
public sealed class OpinionScreenTests(BrowserFixture browser, OpinionHostFixture fixture) : IClassFixture<OpinionHostFixture>
{
    private const string Overflow = "() => document.documentElement.scrollWidth - document.documentElement.clientWidth";

    public static TheoryData<string, int, int, string> EveryStateAtBothSizes()
    {
        var data = new TheoryData<string, int, int, string>();
        foreach (var slug in OpinionPieceCase.Views.Keys)
        {
            data.Add(slug, 390, 844, "celular");
            data.Add(slug, 1366, 768, "1366");
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(EveryStateAtBothSizes))]
    public async Task OpinionPassesTheAccessibilityCheckAtBothSizes(string slug, int width, int height, string size)
    {
        await using var tab = await ScreenSession.SignedInAsync(browser, fixture.Host, fixture.Host.Auditor);
        await tab.Page.SetViewportSizeAsync(width, height);
        _ = await tab.Page.GotoAsync(OpinionPieceCase.AddressOf(slug));
        await Expect(tab.Page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToBeVisibleAsync();

        var overflow = await tab.Page.EvaluateAsync<int>(Overflow);

        Assert.True(overflow <= 0, $"The page is {overflow} px wider than {width} px.");
        await AccessibilityCheck.AssertNoViolationsAsync(tab.Page);
        await RealBackgroundContrast.AssertAaAsync(tab.Page);
        await ModeCapture.SaveAsync(tab.Page, size, $"parecer-{slug}");
    }
}
