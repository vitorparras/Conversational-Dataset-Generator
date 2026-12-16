using Core.Host.Tests.Browser.Fixtures;
using Microsoft.Playwright;

namespace Core.Host.Tests.Browser.Accessibility;

/// <summary>The wait for the animations of the page before it is measured: it goes on while one starts another, and gives up by itself on one that never ends.</summary>
[Trait("Category", "Browser")]
public sealed class RealBackgroundSettlingTests(BrowserFixture browser)
{
    private const string Page = "<style>@keyframes zqx { to { opacity: 0.5; } }</style><p>Texto de prova</p>";

    [Fact]
    public async Task AnimationStartedByTheEndOfAnotherIsWaitedForToo()
    {
        await using var tab = await browser.OpenAsync("about:blank");
        await tab.Page.SetContentAsync(Page);
        await tab.Page.EvaluateAsync(
            "() => { const p = document.querySelector('p'); p.animate([{ opacity: 0 }, { opacity: 1 }], 50).onfinish = () => { "
            + "p.animate([{ opacity: 1 }, { opacity: 0 }], 50).onfinish = () => { p.id = 'zqx-fim'; }; }; }");

        await RealBackgroundContrast.SettleAsync(tab.Page);

        Assert.Equal("zqx-fim", await tab.Page.EvaluateAsync<string>("() => document.querySelector('p').id"));
    }

    [Fact]
    public async Task AnimationThatNeverEndsFailsByNameAtTheLimit()
    {
        await using var tab = await browser.OpenAsync("about:blank");
        await tab.Page.SetContentAsync(Page);
        await tab.Page.EvaluateAsync("() => { document.querySelector('p').style.animation = 'zqx 1s infinite'; }");

        var failure = await Assert.ThrowsAsync<PlaywrightException>(() => RealBackgroundContrast.SettleAsync(tab.Page, 200));

        Assert.Contains("Still animating after 200 ms: zqx", failure.Message, StringComparison.Ordinal);
    }
}
