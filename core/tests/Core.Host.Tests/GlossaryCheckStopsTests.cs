using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Persistence.People;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Core.Host.Tests;

/// <summary>The domains where the check of the glossary stopped: each waits a pause of its own before it is tried again, and the curation of that domain is told until a step of it is made.</summary>
public sealed class GlossaryCheckStopsTests
{
    [Fact]
    public void DomainThatStoppedIsPausedByItselfAndStaysStoppedUntilItIsCleared()
    {
        var clock = new ManualClock();
        var stops = new GlossaryCheckStops(clock);
        stops.Stop(1);
        clock.Advance(GlossaryCheckService.Pause - TimeSpan.FromMilliseconds(1));
        var within = (stops.IsPaused(1), stops.IsStopped(1), stops.IsPaused(2), stops.IsStopped(2));
        clock.Advance(TimeSpan.FromMilliseconds(1));
        var after = (stops.IsPaused(1), stops.IsStopped(1));
        stops.Stop(1);
        var again = stops.IsPaused(1);
        stops.Clear(1);

        Assert.Equal((true, true, false, false), within);
        Assert.Equal((false, true), after);
        Assert.True(again);
        Assert.Equal((false, false), (stops.IsPaused(1), stops.IsStopped(1)));
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(2, false)]
    public async Task GlossaryIsConsultedWithWhetherTheCheckOfItsDomainStopped(int domain, bool stopped)
    {
        var stops = new GlossaryCheckStops(new ManualClock());
        stops.Stop(1);
        await using var services = new ServiceCollection().AddSingleton(stops).BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };
        context.Features.Set(new ScreenReach(PersonFunctions.Curation, ["zqx-dominio"]) { Active = "zqx-dominio" });

        var shown = await GlossaryScreensEndpoint.ConsultedAsync(context, desk: null, domain);

        Assert.Equal((stopped, true), (shown.CheckStopped, shown.TellsWithheld));
    }
}
