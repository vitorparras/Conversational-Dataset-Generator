using Core.Host.Tests.Browser.Accessibility;
using Core.Host.Tests.Browser.Fixtures;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Core.Host.Tests.Browser.Screens;

/// <summary>
/// The screen of the events of access in a real Chromium, over the host with the real gates, the real route and a real chain: the lines stack at the width of a phone with
/// each cell named by its column, and no violation of WCAG 2.1 A and AA on the width of a phone and of a desk, without scrolling sideways.
/// </summary>
[Trait("Category", "Browser")]
public sealed class EventsScreenTests(BrowserFixture browser, EventsHostFixture fixture) : IClassFixture<EventsHostFixture>
{
    private const string Route = "/auditoria/eventos";
    private const string Overflow = "() => document.documentElement.scrollWidth - document.documentElement.clientWidth";

    [Theory]
    [InlineData(390, 844, "celular")]
    [InlineData(1366, 768, "1366")]
    public async Task EventsStackAtThePhoneSizeAndPassTheAccessibilityCheck(int width, int height, string slug)
    {
        await using var tab = await ScreenSession.SignedInAsync(browser, fixture.Host, fixture.Host.Auditor);
        await tab.Page.SetViewportSizeAsync(width, height);
        _ = await tab.Page.GotoAsync(Route);
        await Expect(tab.Page.GetByRole(AriaRole.Heading, new() { Name = "Eventos e acessos", Level = 1 })).ToBeVisibleAsync();

        var rows = tab.Page.Locator("tbody tr");
        await Expect(rows).ToHaveCountAsync(3);
        await Expect(rows.Nth(0)).ToContainTextAsync("custodia");
        await Expect(rows.Nth(1)).ToContainTextAsync("Leu o texto pseudonimizado do item 1");
        await Expect(rows.Nth(2)).ToContainTextAsync($"Concedeu o domínio a {fixture.Host.Curator}");
        await Expect(rows.Nth(2)).ToContainTextAsync(EventsCase.Domain);
        var overflow = await tab.Page.EvaluateAsync<int>(Overflow);

        Assert.True(overflow <= 0, $"The page is {overflow} px wider than {width} px.");
        if (width < 600)
        {
            var first = await rows.Nth(0).Locator("td").Nth(0).BoundingBoxAsync();
            var second = await rows.Nth(0).Locator("td").Nth(1).BoundingBoxAsync();
            Assert.True(second!.Y >= first!.Y + first.Height, "The cells of a line do not stack at the width of a phone.");
        }

        await AccessibilityCheck.AssertNoViolationsAsync(tab.Page);
        await RealBackgroundContrast.AssertAaAsync(tab.Page);
        await ModeCapture.SaveAsync(tab.Page, slug, "eventos-e-acessos");
    }

    [Theory]
    [InlineData("de")]
    [InlineData("ate")]
    public async Task FieldRefusedStaysOnTheLineOfTheOthers(string refused)
    {
        await using var tab = await ScreenSession.SignedInAsync(browser, fixture.Host, fixture.Host.Auditor);
        await tab.Page.SetViewportSizeAsync(1366, 768);
        _ = await tab.Page.GotoAsync($"{Route}?{refused}=zqx");
        await Expect(tab.Page.Locator($"#eventos-{refused}-erro")).ToBeVisibleAsync();

        var from = await tab.Page.Locator("#eventos-de").BoundingBoxAsync();
        var until = await tab.Page.Locator("#eventos-ate").BoundingBoxAsync();

        Assert.True(from!.X + from.Width <= until!.X, "The two fields are not side by side.");
        Assert.Equal(from.Y + from.Height, until.Y + until.Height, tolerance: 1);
    }
}
