using System.Collections.Concurrent;
using Core.Host.Tests.Browser.Fixtures;
using Microsoft.Playwright;

namespace Core.Host.Tests.Browser.Screens;

/// <summary>The page that asks for itself in a real Chromium: once it asked the browser to load it again, it waits for that load and asks nothing more.</summary>
[Trait("Category", "Browser")]
public sealed class FollowedPageTests(BrowserFixture browser, ExportHostFixture fixture) : IClassFixture<ExportHostFixture>
{
    private const int Turn = 5000;
    private const int MostTurns = 5000;
    private const int SpareTurns = 50;

    [Fact]
    public async Task PageBeingLoadedAgainIsNotAskedToLoadOnceMoreWhileTheServerTakesLong()
    {
        await using var tab = await ScreenSession.SignedInAsync(browser, fixture.Host, fixture.Host.Curator);
        var page = tab.Page;
        await page.Clock.InstallAsync();
        _ = await page.GotoAsync(ExportPieceCase.AddressOf("produzindo"));
        await page.Context.ClearCookiesAsync();
        var held = new ConcurrentQueue<IRoute>();
        await page.RouteAsync("**" + ExportPieceCase.AddressOf("produzindo"), route =>
        {
            if (route.Request.ResourceType != "document")
            {
                return route.ContinueAsync();
            }

            held.Enqueue(route);
            return Task.CompletedTask;
        });

        for (var turn = 0; turn < MostTurns && held.IsEmpty; turn++)
        {
            await page.Clock.RunForAsync(Turn);
        }

        for (var turn = 0; turn < SpareTurns; turn++)
        {
            await page.Clock.RunForAsync(Turn);
        }

        var load = Assert.Single(held);
        await load.ContinueAsync();
        await page.WaitForURLAsync("**/entrada*");
    }
}
