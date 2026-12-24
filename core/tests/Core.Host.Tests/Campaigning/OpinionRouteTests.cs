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

/// <summary>The screen of the opinion behind the real gates and the real routes: the evaluation asks for it, the curation only reads it, and no other function reaches it.</summary>
[Trait("Category", "Database")]
public sealed class OpinionRouteTests
{
    private const string Kept = "SELECT count(*)::text FROM content.readiness_opinion";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task EvaluationAsksForTheOpinionAndTheCurationReadsWhichItemsPrevent()
    {
        await using var world = await OpenedAsync();
        await using var host = await StartAsync(world);
        var evaluator = await EvaluatorAsync(world);
        var form = await FormAsync(world);

        var none = await AnswerAsync(host, HttpMethod.Get, ScreenPaths.Opinion, evaluator);
        var issued = await AnswerAsync(host, HttpMethod.Post, ScreenPaths.OpinionNew, evaluator, form);
        var counts = await AnswerAsync(host, HttpMethod.Get, ScreenPaths.Opinion, evaluator);
        var items = await AnswerAsync(host, HttpMethod.Get, ScreenPaths.Opinion, world.Curator);

        Assert.Contains("Nenhum parecer emitido.", none.Page, StringComparison.Ordinal);
        Assert.Equal((HttpStatusCode.SeeOther, ScreenPaths.Opinion), (issued.Status, issued.Location));
        Assert.Equal("1", await world.ScalarAsync(Kept));
        Assert.Contains(OpinionScreen.NotReady, counts.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("itens-que-impedem", counts.Page, StringComparison.Ordinal);
        Assert.Contains("itens-que-impedem", items.Page, StringComparison.Ordinal);
        Assert.DoesNotContain(ScreenPaths.OpinionNew, items.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task OnlyTheEvaluationAsksAndNoOtherFunctionReads()
    {
        await using var world = await OpenedAsync();
        await using var host = await StartAsync(world);
        var evaluator = await EvaluatorAsync(world);
        var form = await FormAsync(world);

        Assert.Equal(HttpStatusCode.NotFound, (await AnswerAsync(host, HttpMethod.Get, ScreenPaths.Opinion, ReversalScreensWorld.Annotator)).Status);
        foreach (var person in new[] { world.Curator, ReversalScreensWorld.Annotator })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await AnswerAsync(host, HttpMethod.Post, ScreenPaths.OpinionNew, person, form)).Status);
        }

        Assert.Equal(HttpStatusCode.NotFound, (await AnswerAsync(host, HttpMethod.Post, ScreenPaths.OpinionNew, evaluator, new Dictionary<string, string> { [OpinionScreen.CampaignField] = "zqx" })).Status);
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await AnswerAsync(host, HttpMethod.Post, ScreenPaths.OpinionNew, evaluator, new Dictionary<string, string> { [OpinionScreen.CampaignField] = form[OpinionScreen.CampaignField] + "0" })).Status);
        Assert.Equal("0", await world.ScalarAsync(Kept));
    }

    // docs/decisoes/0092-parecer-para-duas-funcoes.md: no function but the evaluation and the curation reaches the opinion, not even the arbitration of the same domain.
    [DatabaseFact]
    public async Task ArbitrationOfTheSameDomainIsAnsweredAsIfThereWereNoOpinion()
    {
        await using var world = await OpenedAsync();
        await using var host = await StartAsync(world);
        var evaluator = await EvaluatorAsync(world);
        var arbiter = await PersonAsync(world, "zqx-arbitra", PersonFunctions.Arbitration);
        Assert.Equal(HttpStatusCode.SeeOther, (await AnswerAsync(host, HttpMethod.Post, ScreenPaths.OpinionNew, evaluator, await FormAsync(world))).Status);

        var missing = await AnswerAsync(host, HttpMethod.Get, "/zqx-nao-existe-6250", arbiter);
        var read = await AnswerAsync(host, HttpMethod.Get, ScreenPaths.Opinion, arbiter);
        var unknown = await AnswerAsync(host, HttpMethod.Post, "/zqx-nao-existe-6250", arbiter, await FormAsync(world));
        var asked = await AnswerAsync(host, HttpMethod.Post, ScreenPaths.OpinionNew, arbiter, await FormAsync(world));

        Assert.Equal(HttpStatusCode.OK, (await AnswerAsync(host, HttpMethod.Get, ScreenPaths.Opinion, evaluator)).Status);
        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (read.Status, asked.Status));
        Assert.Equal((missing.Status, missing.Location, missing.Page), (read.Status, read.Location, read.Page));
        Assert.Equal((unknown.Status, unknown.Location, unknown.Page), (asked.Status, asked.Location, asked.Page));
        Assert.Equal("1", await world.ScalarAsync(Kept));
    }

    [DatabaseFact]
    public async Task DomainWithNoCampaignSaysSoAndOneWithNoLimitReadsNothing()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        await using var host = await StartAsync(world);
        await using var unlimited = await StartAsync(world, []);
        var evaluator = await EvaluatorAsync(world);

        var none = await AnswerAsync(host, HttpMethod.Get, ScreenPaths.Opinion, evaluator);
        var refused = await AnswerAsync(unlimited, HttpMethod.Get, ScreenPaths.Opinion, evaluator);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.ServiceUnavailable), (none.Status, refused.Status));
        Assert.Contains("Nenhuma campanha neste domínio.", none.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task OpinionWithNoAttemptLeftKeepsNothingAndTryingAgainLeadsToTheOpinion()
    {
        await using var world = await OpenedAsync();
        await using var host = await StartAsync(world);
        var evaluator = await EvaluatorAsync(world);
        await world.LoseEveryLinkAsync("opinion_issued");

        var failed = await AnswerAsync(host, HttpMethod.Post, ScreenPaths.OpinionNew, evaluator, await FormAsync(world));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, failed.Status);
        Assert.Contains($"<h1>{FailureScreen.Title}</h1>", failed.Page, StringComparison.Ordinal);
        Assert.Equal(ScreenPaths.Opinion, FailurePage.AgainOf(failed.Page));
        Assert.Equal("0", await world.ScalarAsync(Kept));
        Assert.Equal(HttpStatusCode.OK, (await AnswerAsync(host, HttpMethod.Get, ScreenPaths.Opinion, evaluator)).Status);
    }

    [Fact]
    public async Task WithNoDatabaseDeclaredTheHostSaysItCannot()
    {
        await using var host = await SessionedHost.StartAsync(services => services, OpinionScreensEndpoint.Map, Token);

        using var read = await host.GetAsync(ScreenPaths.Opinion, host.Sessions.Open(7), encrypted: true, Token);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, read.StatusCode);
    }

    private static async Task<ReversalScreensWorld> OpenedAsync()
    {
        var world = await ReversalScreensWorld.StartAsync();
        Assert.Equal(HttpStatusCode.SeeOther, (await world.PostAsync(ScreenPaths.Campaign, await CampaignReady.OfAsync(world))).Status);
        return world;
    }

    private static async Task<Dictionary<string, string>> FormAsync(ReversalScreensWorld world) =>
        new() { [OpinionScreen.CampaignField] = await world.ScalarAsync("SELECT max(id)::text FROM content.campaign") };

    private static Task<long> EvaluatorAsync(ReversalScreensWorld world) => PersonAsync(world, "zqx-avaliadora", ProgressScreen.Evaluation);

    /// <summary>A new person who holds the function given in the domain of the campaign, and no other.</summary>
    private static async Task<long> PersonAsync(ReversalScreensWorld world, string name, string function)
    {
        await world.Submissions.Database.RunAsOwnerAsync($"INSERT INTO public.person (name, function_name) VALUES ('{name}', '{function}')");
        var person = long.Parse(await world.ScalarAsync($"SELECT id::text FROM public.person WHERE name = '{name}'"), CultureInfo.InvariantCulture);
        await SeededGrants.GrantAsync(world.Submissions.Database, person, SubmissionWorld.NameOf(SubmissionWorld.Domain), function);
        return person;
    }

    private static Task<SessionedHost> StartAsync(ReversalScreensWorld world, Dictionary<string, int>? limits = null)
    {
        var source = world.Submissions.DataSource;
        return SessionedHost.StartAsync(
            services => services
                .AddSingleton(new ServiceCollection().AddSingleton(source).BuildServiceProvider())
                .AddSingleton(provider => new OperatorAdministration(
                    new PersonRegistry(source), new PersonCredentials(source, new PasswordDerivation(1)), provider.GetRequiredService<SessionStore>(), new PersonNotices(source)))
                .AddSingleton<DomainGrants>(new RegisteredDomainGrants(source)).AddSingleton(new DomainListing(source))
                .AddSingleton(new Measurements(source, TimeProvider.System, CampaignReadingsMeasure.Measure, ToldMeasurement.Telling))
                .AddSingleton(new ReadinessOpinions(source, TimeProvider.System, CampaignOpinion.Judge, CampaignReadingsMeasure.Measure, ToldMeasurement.Telling))
                .AddSingleton(new MeasurementLimits(limits ?? new Dictionary<string, int> { [SubmissionWorld.NameOf(SubmissionWorld.Domain)] = 1 }, new Dictionary<string, int>())),
            routes =>
            {
                ScreenGate.Use((IApplicationBuilder)routes);
                OpinionScreensEndpoint.Map(routes);
            },
            Token);
    }

    private static async Task<Reply> AnswerAsync(SessionedHost host, HttpMethod method, string route, long person, Dictionary<string, string>? form = null)
    {
        using var request = new HttpRequestMessage(method, new Uri(route, UriKind.Relative)) { Content = form is null ? null : new FormUrlEncodedContent(form) };
        request.Headers.Accept.ParseAdd(SampleReviewWorld.Browser);
        using var response = await host.SendAsync(request, host.Sessions.Open(person), encrypted: true, Token);
        return new Reply(response.StatusCode, response.Headers.Location?.OriginalString, WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(Token)));
    }
}
