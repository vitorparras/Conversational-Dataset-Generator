using System.Globalization;
using System.Net;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Core.Host.Tests;

/// <summary>An act under a limit, asked by the form of a screen: the request that comes too soon goes back to the screen with the wait, and the screen says the wait the session still has.</summary>
public sealed class RepetitionTests
{
    private const string Route = "/zqx-ato";
    private const string Screen = "/zqx-tela";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task RequestWithinTheWindowGoesBackToTheScreenWithTheWaitAndAnotherSessionIsNotHeld()
    {
        var clock = new ManualClock();
        await using var host = await StartedAsync(clock, new RepetitionLimit());
        var session = host.SeedSession();

        var first = await AskedAsync(session);
        clock.Advance(TimeSpan.FromMilliseconds(17_500));
        var again = await AskedAsync(session);
        var other = await AskedAsync(host.SeedSession());
        clock.Advance(TimeSpan.FromMilliseconds(42_500));
        var after = await AskedAsync(session);

        Assert.Equal((null, $"{Screen}?{RepetitionNotice.Key}=43", null, null), (first, again, other, after));

        async Task<string?> AskedAsync(string asking)
        {
            using var response = await host.PostAsync(Route, "{}", asking, Token);
            return response.Headers.Location?.OriginalString;
        }
    }

    [Theory]
    [InlineData(null, 0, null)]
    [InlineData("60", 0, 60)]
    [InlineData("60", 17_500, 43)]
    [InlineData("5", 17_500, 43)]
    [InlineData("zqx", 59_500, 1)]
    [InlineData("60", 60_000, null)]
    public async Task WaitSaidIsTheOneTheSessionStillHas(string? typed, int passed, int? wait)
    {
        var clock = new ManualClock();
        var limit = new RepetitionLimit();
        await using var host = await StartedAsync(clock, limit);
        var session = host.SeedSession();
        _ = await host.PostAsync(Route, "{}", session, Token);
        clock.Advance(TimeSpan.FromMilliseconds(passed));

        Assert.Equal(wait?.ToString(CultureInfo.InvariantCulture) ?? "", await WaitedAsync(host, typed, session));
    }

    [Fact]
    public async Task WaitTypedInTheAddressIsNotSaidToWhoAskedForNothing()
    {
        await using var host = await StartedAsync(new ManualClock(), new RepetitionLimit());

        Assert.Equal("", await WaitedAsync(host, "43", host.SeedSession()));
    }

    [Fact]
    public async Task ReadingTheWaitDoesNotStartOne()
    {
        await using var host = await StartedAsync(new ManualClock(), new RepetitionLimit());
        var session = host.SeedSession();

        _ = await WaitedAsync(host, "43", session);
        using var asked = await host.PostAsync(Route, "{}", session, Token);

        Assert.Equal(HttpStatusCode.NoContent, asked.StatusCode);
    }

    [Fact]
    public void OfTheRequestsOfASessionAtTheSameMomentOnlyOneIsAdmitted()
    {
        const int Together = 8;
        var now = new ManualClock().GetUtcNow();
        for (var round = 0; round < 200; round++)
        {
            var limit = new RepetitionLimit();
            var admitted = 0;
            using var start = new Barrier(Together);
            var asking = Enumerable.Range(0, Together).Select(_ => new Thread(() =>
            {
                start.SignalAndWait(CancellationToken.None);
                if (limit.Admit("zqx-sessao", now) is null)
                {
                    _ = Interlocked.Increment(ref admitted);
                }
            })).ToList();

            asking.ForEach(thread => thread.Start());
            asking.ForEach(thread => thread.Join());

            Assert.Equal(1, admitted);
        }
    }

    /// <summary>A host with the act under the limit and a screen that says only the seconds the session still waits.</summary>
    private static Task<SessionedHost> StartedAsync(ManualClock clock, RepetitionLimit limit) => SessionedHost.StartAsync(
        services => services.AddSingleton<TimeProvider>(clock),
        routes =>
        {
            _ = routes.MapPost(Route, (HttpContext context) => Repetition.Refused(context, limit, Screen) ?? Results.NoContent());
            _ = routes.MapGet(Screen, (HttpContext context) => Results.Text(Repetition.WaitOf(context, limit)?.ToString(CultureInfo.InvariantCulture)));
        },
        Token);

    private static async Task<string> WaitedAsync(SessionedHost host, string? typed, string session)
    {
        using var response = await host.GetAsync(typed is null ? Screen : $"{Screen}?{RepetitionNotice.Key}={typed}", session, encrypted: true, Token);
        return await response.Content.ReadAsStringAsync(Token);
    }
}
