using Core.Host.Tests.Browser.Fixtures;

namespace Core.Host.Tests.Browser.Accessibility;

/// <summary>The photographs of the screens, which are for whoever reviews the design: one that cannot be taken or saved leaves a warning, and the test of the screen goes on.</summary>
[Trait("Category", "Browser")]
public sealed class ModeCaptureTests(BrowserFixture browser)
{
    [Fact]
    public async Task PhotographThatCannotBeSavedIsAWarning()
    {
        await using var tab = await browser.OpenAsync("about:blank");

        // A folder under a file never exists nor can be made.
        await ModeCapture.WriteAsync(tab.Page, Path.Combine(typeof(ModeCapture).Assembly.Location, "zqx"), "zqx-pasta.png");

        Assert.Contains("zqx-pasta.png", Assert.Single(TestContext.Current.Warnings!), StringComparison.Ordinal);
    }

    [Fact]
    public async Task PhotographThatCannotBeTakenIsAWarning()
    {
        await using var tab = await browser.OpenAsync("about:blank");
        await tab.Page.CloseAsync();

        await ModeCapture.WriteAsync(tab.Page, AppContext.BaseDirectory, "zqx-fechada.png");

        Assert.Contains("zqx-fechada.png", Assert.Single(TestContext.Current.Warnings!), StringComparison.Ordinal);
    }
}
