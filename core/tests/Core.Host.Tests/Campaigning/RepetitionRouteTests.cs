using System.Globalization;
using System.Net;
using Core.Host.Campaigning;
using Core.Host.Endpoints;
using Core.Host.Operators;
using Core.Host.Screens;
using Core.Host.Tests.Submissions;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Measuring;
using Core.Persistence.Content.Opinions;
using Core.Persistence.Domains;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Sessions;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace Core.Host.Tests.Campaigning;

/// <summary>Measuring and issuing an opinion behind the real gates and the real routes, each once a minute for a session.</summary>
[Trait("Category", "Database")]
public sealed class RepetitionRouteTests
{
    private const string Opinions = "SELECT count(*)::text FROM content.readiness_opinion";
    private const string Wait = $"?{RepetitionNotice.Key}=";
    private const string Kept = $"?{MeasurementScreen.ResultKey}={MeasurementScreen.Measured}";
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(60);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task SecondMeasureWithinTheMinuteIsRefused()
    {
        await using var world = await OpenedAsync();
        var clock = new ManualClock();
        var measurings = 0;
        await using var host = await StartAsync(world, clock, campaign =>
        {
            measurings++;
            return CampaignReadingsMeasure.Measure(campaign);
        });
        var session = host.Sessions.Open(await EvaluatorAsync(world));
        var form = await FormAsync(world);
        var screen = ScreenPaths.MeasurementOf(long.Parse(form[MeasurementScreen.CampaignField], CultureInfo.InvariantCulture));

        var first = await AnswerAsync(host, HttpMethod.Post, ScreenPaths.MeasurementNew, session, form);
        var recorded = await world.ScalarAsync(ReversalScreensWorld.CountEvents);
        var second = await AnswerAsync(host, HttpMethod.Post, ScreenPaths.MeasurementNew, session, form);
        var recordedAfter = await world.ScalarAsync(ReversalScreensWorld.CountEvents);
        var measuringsWithin = measurings;
        var shown = await AnswerAsync(host, HttpMethod.Get, screen + Wait + "60", session);
        clock.Advance(Window - TimeSpan.FromSeconds(1));
        var early = await AnswerAsync(host, HttpMethod.Post, ScreenPaths.MeasurementNew, session, form);
        clock.Advance(TimeSpan.FromSeconds(1));
        var after = await AnswerAsync(host, HttpMethod.Post, ScreenPaths.MeasurementNew, session, form);

        Assert.Equal((screen + Kept, screen + Wait + "60", screen + Wait + "1"), (first.Location, second.Location, early.Location));
        Assert.Equal((1, 2), (measuringsWithin, measurings));
        Assert.Equal(recorded, recordedAfter);
        Assert.StartsWith($"{screen}?{MeasurementScreen.ResultKey}=", after.Location, StringComparison.Ordinal);
        Assert.Contains("Tente de novo em 60 segundos.", shown.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task SecondOpinionWithinTheMinuteIsRefusedAndNothingIsKept()
    {
        await using var world = await OpenedAsync();
        var clock = new ManualClock();
        await using var host = await StartAsync(world, clock);
        var session = host.Sessions.Open(await EvaluatorAsync(world));
        var form = await FormAsync(world);

        var first = await AnswerAsync(host, HttpMethod.Post, ScreenPaths.OpinionNew, session, form);
        var recorded = await world.ScalarAsync(ReversalScreensWorld.CountEvents);
        var second = await AnswerAsync(host, HttpMethod.Post, ScreenPaths.OpinionNew, session, form);
        var recordedAfter = await world.ScalarAsync(ReversalScreensWorld.CountEvents);
        var keptWithin = await world.ScalarAsync(Opinions);
        var shown = await AnswerAsync(host, HttpMethod.Get, ScreenPaths.Opinion + Wait + "60", session);
        clock.Advance(Window);
        var after = await AnswerAsync(host, HttpMethod.Post, ScreenPaths.OpinionNew, session, form);

        Assert.Equal((ScreenPaths.Opinion, ScreenPaths.Opinion + Wait + "60", ScreenPaths.Opinion), (first.Location, second.Location, after.Location));
        Assert.Equal(("1", "2"), (keptWithin, await world.ScalarAsync(Opinions)));
        Assert.Equal(recorded, recordedAfter);
        Assert.Contains("Tente de novo em 60 segundos.", shown.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task AnotherSessionIsNotHeld()
    {
        await using var world = await OpenedAsync();
        await using var host = await StartAsync(world, new ManualClock());
        var evaluator = await EvaluatorAsync(world);
        var form = await FormAsync(world);

        _ = await AnswerAsync(host, HttpMethod.Post, ScreenPaths.OpinionNew, host.Sessions.Open(evaluator), form);
        var other = await AnswerAsync(host, HttpMethod.Post, ScreenPaths.OpinionNew, host.Sessions.Open(evaluator), form);

        Assert.Equal((HttpStatusCode.SeeOther, ScreenPaths.Opinion), (other.Status, other.Location));
        Assert.Equal("2", await world.ScalarAsync(Opinions));
    }

    [DatabaseFact]
    public async Task NormalUseIsNotRefused()
    {
        await using var world = await OpenedAsync();
        await using var host = await StartAsync(world, new ManualClock());
        var session = host.Sessions.Open(await EvaluatorAsync(world));
        var form = await FormAsync(world);
        var mistyped = new Dictionary<string, string> { [MeasurementScreen.CampaignField] = "zqx" };

        var unread = await AnswerAsync(host, HttpMethod.Post, ScreenPaths.MeasurementNew, session, mistyped);
        var measured = await AnswerAsync(host, HttpMethod.Post, ScreenPaths.MeasurementNew, session, form);
        var issued = await AnswerAsync(host, HttpMethod.Post, ScreenPaths.OpinionNew, session, form);

        Assert.Equal(HttpStatusCode.NotFound, unread.Status);
        Assert.EndsWith(Kept, measured.Location, StringComparison.Ordinal);
        Assert.Equal(ScreenPaths.Opinion, issued.Location);
    }

    private static async Task<ReversalScreensWorld> OpenedAsync()
    {
        var world = await ReversalScreensWorld.StartAsync();
        Assert.Equal(HttpStatusCode.SeeOther, (await world.PostAsync(ScreenPaths.Campaign, await CampaignReady.OfAsync(world))).Status);
        return world;
    }

    /// <summary>The form of either act, which names the campaign by the same field.</summary>
    private static async Task<Dictionary<string, string>> FormAsync(ReversalScreensWorld world)
    {
        Assert.Equal(MeasurementScreen.CampaignField, OpinionScreen.CampaignField);
        return new() { [MeasurementScreen.CampaignField] = await world.ScalarAsync("SELECT max(id)::text FROM content.campaign") };
    }

    private static async Task<long> EvaluatorAsync(ReversalScreensWorld world)
    {
        await world.Submissions.Database.RunAsOwnerAsync($"INSERT INTO public.person (name, function_name) VALUES ('zqx-avaliadora', '{ProgressScreen.Evaluation}')");
        var person = long.Parse(await world.ScalarAsync("SELECT id::text FROM public.person WHERE name = 'zqx-avaliadora'"), CultureInfo.InvariantCulture);
        await SeededGrants.GrantAsync(world.Submissions.Database, person, SubmissionWorld.NameOf(SubmissionWorld.Domain), ProgressScreen.Evaluation);
        return person;
    }

    private static Task<SessionedHost> StartAsync(ReversalScreensWorld world, ManualClock clock, CampaignMeasuring? measuring = null)
    {
        var source = world.Submissions.DataSource;
        return SessionedHost.StartAsync(
            services => services
                .AddSingleton(new ServiceCollection().AddSingleton(source).BuildServiceProvider()).AddSingleton<TimeProvider>(clock)
                .AddSingleton(provider => new OperatorAdministration(
                    new PersonRegistry(source), new PersonCredentials(source, new PasswordDerivation(1)), provider.GetRequiredService<SessionStore>(), new PersonNotices(source)))
                .AddSingleton<DomainGrants>(new RegisteredDomainGrants(source)).AddSingleton(new DomainListing(source))
                .AddSingleton(new Campaigns(source, TimeProvider.System, CampaignDraws.Drawing))
                .AddSingleton(new Measurements(source, TimeProvider.System, measuring ?? CampaignReadingsMeasure.Measure, ToldMeasurement.Telling))
                .AddSingleton(new ReadinessOpinions(source, TimeProvider.System, CampaignOpinion.Judge, CampaignReadingsMeasure.Measure, ToldMeasurement.Telling))
                .AddSingleton(new MeasurementLimits(new Dictionary<string, int> { [SubmissionWorld.NameOf(SubmissionWorld.Domain)] = 1 }, new Dictionary<string, int>())),
            routes =>
            {
                ScreenGate.Use((IApplicationBuilder)routes);
                MeasurementScreensEndpoint.Map(routes);
                OpinionScreensEndpoint.Map(routes);
            },
            Token);
    }

    private static async Task<Reply> AnswerAsync(SessionedHost host, HttpMethod method, string route, string session, Dictionary<string, string>? form = null)
    {
        using var request = new HttpRequestMessage(method, new Uri(route, UriKind.Relative)) { Content = form is null ? null : new FormUrlEncodedContent(form) };
        request.Headers.Accept.ParseAdd(SampleReviewWorld.Browser);
        using var response = await host.SendAsync(request, session, encrypted: true, Token);
        return new Reply(response.StatusCode, response.Headers.Location?.OriginalString, WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(Token)));
    }
}
