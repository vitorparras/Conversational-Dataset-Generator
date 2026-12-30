using Core.Host.Tests.Browser.Fixtures;
using Microsoft.Playwright;

namespace Core.Host.Tests.Browser.Screens;

/// <summary>The page that asks for itself in a real Chromium: once it asked the browser to load it again, it asks nothing more.</summary>
[Trait("Category", "Browser")]
public sealed class FollowedPageTests(BrowserFixture browser, ExportHostFixture fixture) : IClassFixture<ExportHostFixture>
{
    private const int Turn = 5000;
    private const int MostTurns = 5000;
    private const int SpareTurns = 50;

    [Fact]
    public async Task PageThatAskedToBeLoadedAgainDoesNotAskOnceMore()
    {
        await using var tab = await ScreenSession.SignedInAsync(browser, fixture.Host, fixture.Host.Curator);
        var page = tab.Page;
        await page.Clock.InstallAsync();
        _ = await page.GotoAsync(ExportPieceCase.AddressOf("produzindo"));
        await page.Context.ClearCookiesAsync();
        var loads = 0;
        await page.RouteAsync("**" + ExportPieceCase.AddressOf("produzindo"), route =>
        {
            if (route.Request.ResourceType != "document")
            {
                return route.ContinueAsync();
            }

            // An answer without content leaves the page where it is, still counting its turns; a load held back would hold the clock of the page as well.
            _ = Interlocked.Increment(ref loads);
            return route.FulfillAsync(new() { Status = 204 });
        });

        for (var turn = 0; turn < MostTurns && Volatile.Read(ref loads) == 0; turn++)
        {
            await page.Clock.RunForAsync(Turn);
        }

        for (var turn = 0; turn < SpareTurns; turn++)
        {
            await page.Clock.RunForAsync(Turn);
        }

        Assert.Equal(1, Volatile.Read(ref loads));
    }
}
