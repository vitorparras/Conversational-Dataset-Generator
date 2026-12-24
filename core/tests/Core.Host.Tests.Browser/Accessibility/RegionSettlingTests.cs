using Core.Host.Tests.Browser.Fixtures;
using Core.Host.Tests.Browser.Trial;
using Deque.AxeCore.Commons;
using Deque.AxeCore.Playwright;
using Microsoft.Playwright;
using Xunit.Sdk;
using static Microsoft.Playwright.Assertions;

namespace Core.Host.Tests.Browser.Accessibility;

/// <summary>The checks of a region that waits for its answer: it is faded until the answer is in, and only what is there afterwards is measured.</summary>
[Trait("Category", "Browser")]
public sealed class RegionSettlingTests(BrowserFixture browser)
{
    [Fact]
    public async Task RegionFadedWhileItWaitsIsMeasuredOnlyOnceItsAnswerIsIn()
    {
        var answer = new TaskCompletionSource();
        await using var tab = await HeldAsync(answer.Task);
        AxeResult faded;
        PlaywrightException failure;
        try
        {
            await AskAgainAsync(tab);
            await Expect(tab.Page.Locator("#lista")).ToHaveCSSAsync("opacity", "0.6");
            faded = await tab.Page.RunAxe();
            failure = await Assert.ThrowsAsync<PlaywrightException>(() => RealBackgroundContrast.SettleAsync(tab.Page, 500));
        }
        finally
        {
            answer.SetResult();
        }

        await AccessibilityCheck.AssertNoViolationsAsync(tab.Page);

        var contrast = Assert.Single(faded.Violations, violation => violation.Id == "color-contrast");
        Assert.Contains(contrast.Nodes, node => node.Html.Contains("id=\"filtrar\"", StringComparison.Ordinal));
        Assert.Contains("after 500 ms: region lista", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ButtonOfLowContrastStillFailsOnceTheAnswerIsIn()
    {
        var answer = new TaskCompletionSource();
        await using var tab = await HeldAsync(answer.Task);
        try
        {
            await AskAgainAsync(tab);
            _ = await tab.Page.EvaluateAsync(
                "() => { for (const name of ['--accent', '--accent-hover']) { document.documentElement.style.setProperty(name, '#8a97a5'); } }");
        }
        finally
        {
            answer.SetResult();
        }

        var failure = await Assert.ThrowsAnyAsync<XunitException>(() => AccessibilityCheck.AssertNoViolationsAsync(tab.Page));

        Assert.Contains("color-contrast", failure.Message, StringComparison.Ordinal);
        Assert.Contains("id=\"filtrar\"", failure.Message, StringComparison.Ordinal);
        await Expect(tab.Page.Locator("#lista")).ToHaveCSSAsync("opacity", "1");
    }

    /// <summary>The list open, with the next answer to it held until the task given ends.</summary>
    private async Task<BrowserTab> HeldAsync(Task answer)
    {
        var tab = await browser.OpenAsync(TrialRoutes.List);
        await tab.Page.RouteAsync($"**{TrialRoutes.List}?*", async route =>
        {
            await answer;
            await route.ContinueAsync();
        });
        return tab;
    }

    /// <summary>Asks the list again by its secondary button; called inside the try that lets the answer go, for the wait may fail.</summary>
    private static async Task AskAgainAsync(BrowserTab tab)
    {
        await tab.Page.Locator("#filtrar").ClickAsync();
        await Expect(tab.Page.Locator("#lista")).ToHaveAttributeAsync("aria-busy", "true");
    }
}
