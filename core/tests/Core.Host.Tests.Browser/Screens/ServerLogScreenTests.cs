using Core.Host.Tests.Browser.Accessibility;
using Core.Host.Tests.Browser.Fixtures;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Core.Host.Tests.Browser.Screens;

/// <summary>
/// The screen of the server's log (issue #606) in a real Chromium, over the host with the real gates, the real route and a real chain: each line beside what the chain says of it and the
/// summary above them; reached by the function of audit alone; and no violation of WCAG 2.1 A and AA on the width of a phone and of a desk, without scrolling sideways.
/// </summary>
[Trait("Category", "Browser")]
public sealed class ServerLogScreenTests(BrowserFixture browser, ServerLogHostFixture fixture) : IClassFixture<ServerLogHostFixture>
{
    private const string Route = "/auditoria/servidor";
    private const string Overflow = "() => document.documentElement.scrollWidth - document.documentElement.clientWidth";

    [Fact]
    public async Task ServerLogShowsTheComparisonWithTheChain()
    {
        await using var tab = await OpenAsync(fixture.Host.Auditor);

        await Expect(tab.Page.Locator("p.status")).ToContainTextAsync("Com diferença");
        await Expect(tab.Page.Locator("p.status")).ToContainTextAsync("3 linhas");
        var rows = tab.Page.Locator("tbody tr");
        await Expect(rows).ToHaveCountAsync(3);
        await Expect(rows.Nth(0)).ToContainTextAsync("public.custody_event");
        await Expect(rows.Nth(0).Locator("td").Last).ToHaveAccessibleNameAsync("Não se compara");
        await Expect(rows.Nth(1)).ToContainTextAsync(ServerLogCase.OtherRole);
        await Expect(rows.Nth(1).Locator("td").Last).ToHaveAccessibleNameAsync("Sem evento na cadeia");
        await Expect(rows.Nth(2)).ToContainTextAsync("Escrita (INSERT)");
        await Expect(rows.Nth(2).Locator("td").Nth(0)).ToHaveTextAsync("aplicação");
        await Expect(rows.Nth(2).Locator("td").Last).ToHaveAccessibleNameAsync("Confere");
        await Expect(tab.Page.Locator("body")).Not.ToContainTextAsync("zqx-text");
    }

    [Fact]
    public async Task AdministrationFindsNoServerLog()
    {
        await using var tab = await ScreenSession.SignedInAsync(browser, fixture.Host, fixture.Host.Administrator);

        var response = await tab.Page.GotoAsync(Route);

        Assert.Equal(404, response?.Status);
    }

    [Theory]
    [InlineData(390, 844, "celular")]
    [InlineData(1366, 768, "1366")]
    public async Task ServerLogPassesTheAccessibilityCheckAtBothSizes(int width, int height, string slug)
    {
        await using var tab = await OpenAsync(fixture.Host.Auditor);
        await tab.Page.SetViewportSizeAsync(width, height);

        var overflow = await tab.Page.EvaluateAsync<int>(Overflow);

        Assert.True(overflow <= 0, $"The page is {overflow} px wider than {width} px.");
        await AccessibilityCheck.AssertNoViolationsAsync(tab.Page);
        await RealBackgroundContrast.AssertAaAsync(tab.Page);
        await ModeCapture.SaveAsync(tab.Page, slug, "registro-do-servidor");
    }

    private async Task<BrowserTab> OpenAsync(string name)
    {
        var tab = await ScreenSession.SignedInAsync(browser, fixture.Host, name);
        try
        {
            _ = await tab.Page.GotoAsync(Route);
            await Expect(tab.Page.GetByRole(AriaRole.Heading, new() { Name = "Registro do servidor", Level = 1 })).ToBeVisibleAsync();
            return tab;
        }
        catch
        {
            await tab.DisposeAsync();
            throw;
        }
    }
}
