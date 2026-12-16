using Core.Host.Tests.Browser.Fixtures;

namespace Core.Host.Tests.Browser.Accessibility;

/// <summary>The check of axe on a page made up for the test, whose text only reads once its transition is over.</summary>
[Trait("Category", "Browser")]
public sealed class AccessibilityCheckTests(BrowserFixture browser)
{
    /// <summary>A text that stays faint for two seconds and turns black at the end, beside one whose transition is cancelled half way.</summary>
    private const string Turning = "<!doctype html><html lang=\"pt-BR\"><head><title>Prova</title></head><body style=\"background:#fff\"><main>"
        + "<p id=\"texto\" style=\"color:#eee;transition:color 2s steps(1, end)\">Texto em transição de prova</p>"
        + "<p id=\"cancelado\" style=\"color:#000\">Texto cancelado de prova</p></main></body></html>";

    private const string Turn = "() => { const text = document.getElementById('texto'); getComputedStyle(text).color; text.style.color = '#000'; "
        + "const cancelled = document.getElementById('cancelado').animate([{ opacity: 1 }, { opacity: 0.9 }], 60000); setTimeout(() => cancelled.cancel(), 100); "
        + "return getComputedStyle(text).color; }";

    [Fact]
    public async Task ColoursAreReadOnceTheTransitionsAreOver()
    {
        await using var tab = await browser.OpenAsync("about:blank");
        await tab.Page.SetContentAsync(Turning);
        Assert.Equal("rgb(238, 238, 238)", await tab.Page.EvaluateAsync<string>(Turn));

        await AccessibilityCheck.AssertNoViolationsAsync(tab.Page);

        Assert.Equal("rgb(0, 0, 0)", await tab.Page.EvaluateAsync<string>("() => getComputedStyle(document.getElementById('texto')).color"));
    }
}
