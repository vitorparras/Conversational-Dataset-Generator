using Core.Host.Endpoints;
using Core.Host.Screens;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Core.Host.Tests;

/// <summary>An act under a limit, asked by the form of a screen: the request that comes too soon goes back to the screen with the wait, and the screen says only a wait the limit could have given.</summary>
public sealed class RepetitionTests
{
    private const string Route = "/zqx-ato";
    private const string Screen = "/zqx-tela";

    [Fact]
    public async Task RequestWithinTheWindowGoesBackToTheScreenWithTheWaitAndAnotherSessionIsNotHeld()
    {
        var token = TestContext.Current.CancellationToken;
        var clock = new ManualClock();
        var limit = new RepetitionLimit();
        await using var host = await SessionedHost.StartAsync(
            services => services.AddSingleton<TimeProvider>(clock),
            routes => routes.MapPost(Route, (HttpContext context) => Repetition.Refused(context, limit, Screen) ?? Results.NoContent()),
            token);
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
            using var response = await host.PostAsync(Route, "{}", asking, token);
            return response.Headers.Location?.OriginalString;
        }
    }

    [Theory]
    [InlineData("1", 1)]
    [InlineData("60", 60)]
    [InlineData("0", null)]
    [InlineData("61", null)]
    [InlineData("-5", null)]
    [InlineData("zqx", null)]
    [InlineData("", null)]
    public void OnlyAWaitTheLimitCouldHaveGivenIsSaid(string typed, int? wait)
    {
        var context = new DefaultHttpContext();
        context.Request.QueryString = QueryString.Create(RepetitionNotice.Key, typed);

        Assert.Equal(wait, Repetition.WaitOf(context));
    }
}
