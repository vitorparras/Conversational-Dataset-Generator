using System.Globalization;
using System.Net;
using Core.Host.Campaigning;
using Core.Host.Endpoints;
using Core.Host.Operators;
using Core.Host.Screens;
using Core.Host.Tests.Submissions;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Measuring;
using Core.Persistence.Domains;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Sessions;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace Core.Host.Tests.Campaigning;

/// <summary>
/// The screens of the agreement behind the real gates and the real routes: only the evaluation of the domain reaches them, each reading goes to the chain, only the form measures, and the people are
/// in them by code.
/// </summary>
[Trait("Category", "Database")]
public sealed class MeasurementRouteTests
{
    private const string Missing = "/zqx-nao-existe-6240";
    private const string Evaluator = "zqx-avaliadora";
    private const string Kept = "SELECT count(*)::text FROM content.measurement";
    private const string Readings = "SELECT coalesce(string_agg(actor_person_id::text, ',' ORDER BY sequence), '') FROM public.custody_event WHERE step = 'metrics_read'";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task ReadingTheMeasureIsRecorded()
    {
        await using var world = await ReadAlikeAsync();
        await using var host = await StartAsync(world);
        var evaluator = await EvaluatorAsync(world);
        var campaign = await CampaignAsync(world);
        var form = new Dictionary<string, string> { [MeasurementScreen.CampaignField] = campaign };

        var measured = await AnswerAsync(host, HttpMethod.Post, ScreenPaths.MeasurementNew, evaluator, form);
        var again = await AnswerAsync(host, HttpMethod.Post, ScreenPaths.MeasurementNew, evaluator, form);
        var before = await world.ScalarAsync(Readings);
        var summary = await AnswerAsync(host, HttpMethod.Get, ScreenPaths.Measurement, evaluator);
        var people = await AnswerAsync(host, HttpMethod.Get, $"{ScreenPaths.Measurement}/{campaign}?{MeasurementScreen.ViewKey}={MeasurementScreen.Readers}", evaluator);

        Assert.Equal((HttpStatusCode.SeeOther, $"{ScreenPaths.Measurement}/{campaign}?resultado=medida"), (measured.Status, measured.Location));
        Assert.Equal((HttpStatusCode.SeeOther, $"{ScreenPaths.Measurement}/{campaign}?resultado=cedo"), (again.Status, again.Location));
        Assert.Equal((string.Empty, "1"), (before, await world.ScalarAsync(Kept)));
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (summary.Status, people.Status));
        Assert.Contains("3 itens", summary.Page, StringComparison.Ordinal);
        Assert.Contains($"<h1>{MeasurementReadersScreen.Title}</h1>", people.Page, StringComparison.Ordinal);
        Assert.Contains(await world.ScalarAsync("SELECT min(label) FROM content.campaign_person"), people.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("zqx-active", people.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("zqx-anotadora-b", people.Page, StringComparison.Ordinal);
        Assert.Equal($"{evaluator},{evaluator}", await world.ScalarAsync(Readings));
    }

    [DatabaseFact]
    public async Task MeasurementWithNoAttemptLeftKeepsNothingAndTryingAgainLeadsToTheCampaign()
    {
        await using var world = await ReadAlikeAsync();
        await using var host = await StartAsync(world);
        var evaluator = await EvaluatorAsync(world);
        var campaign = await CampaignAsync(world);
        await world.LoseEveryLinkAsync("measurement_recorded");

        var failed = await AnswerAsync(host, HttpMethod.Post, ScreenPaths.MeasurementNew, evaluator, new Dictionary<string, string> { [MeasurementScreen.CampaignField] = campaign });

        Assert.Equal(HttpStatusCode.ServiceUnavailable, failed.Status);
        Assert.Contains($"<h1>{FailureScreen.Title}</h1>", failed.Page, StringComparison.Ordinal);
        var again = FailurePage.AgainOf(failed.Page);
        Assert.Equal($"{ScreenPaths.Measurement}/{campaign}", again);
        Assert.Equal("0", await world.ScalarAsync(Kept));
        Assert.Equal(HttpStatusCode.OK, (await AnswerAsync(host, HttpMethod.Get, again, evaluator)).Status);
    }

    [DatabaseFact]
    public async Task OnlyEvaluationReachesTheAgreement()
    {
        await using var world = await ReadAlikeAsync();
        await using var host = await StartAsync(world);
        var evaluator = await EvaluatorAsync(world);
        var campaign = await CampaignAsync(world);
        var form = new Dictionary<string, string> { [MeasurementScreen.CampaignField] = campaign };

        foreach (var person in new[] { world.Curator, ReversalScreensWorld.Annotator })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await AnswerAsync(host, HttpMethod.Get, Missing, person)).Status);
            Assert.Equal(HttpStatusCode.NotFound, (await AnswerAsync(host, HttpMethod.Get, ScreenPaths.Measurement, person)).Status);
            Assert.Equal(HttpStatusCode.NotFound, (await AnswerAsync(host, HttpMethod.Get, $"{ScreenPaths.Measurement}/{campaign}", person)).Status);
            Assert.Equal(HttpStatusCode.NotFound, (await AnswerAsync(host, HttpMethod.Post, ScreenPaths.MeasurementNew, person, form)).Status);
        }

        Assert.Equal((string.Empty, "0"), (await world.ScalarAsync(Readings), await world.ScalarAsync(Kept)));
        Assert.Equal(HttpStatusCode.NotFound, (await AnswerAsync(host, HttpMethod.Get, $"{ScreenPaths.Measurement}/{campaign}0", evaluator)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await AnswerAsync(host, HttpMethod.Get, $"{ScreenPaths.Measurement}?{MeasurementScreen.ViewKey}=zqx", evaluator)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await AnswerAsync(host, HttpMethod.Post, ScreenPaths.MeasurementNew, evaluator, new Dictionary<string, string> { [MeasurementScreen.CampaignField] = "zqx" })).Status);
    }

    // docs/requisitos/029-metrica-sem-texto.md: no function but the evaluation of the domain reaches its metrics, not even the arbitration of the same domain.
    [DatabaseFact]
    public async Task ArbitrationOfTheSameDomainIsAnsweredAsIfThereWereNoAgreement()
    {
        await using var world = await ReadAlikeAsync();
        await using var host = await StartAsync(world);
        var evaluator = await EvaluatorAsync(world);
        var arbiter = await PersonAsync(world, "zqx-arbitra", PersonFunctions.Arbitration);
        var campaign = await CampaignAsync(world);
        var form = new Dictionary<string, string> { [MeasurementScreen.CampaignField] = campaign };

        var missing = await AnswerAsync(host, HttpMethod.Get, Missing, arbiter);
        var listed = await AnswerAsync(host, HttpMethod.Get, ScreenPaths.Measurement, arbiter);
        var read = await AnswerAsync(host, HttpMethod.Get, $"{ScreenPaths.Measurement}/{campaign}", arbiter);
        var unknown = await AnswerAsync(host, HttpMethod.Post, Missing, arbiter, form);
        var measured = await AnswerAsync(host, HttpMethod.Post, ScreenPaths.MeasurementNew, arbiter, form);

        Assert.Equal(Enumerable.Repeat(HttpStatusCode.NotFound, 4), [missing.Status, listed.Status, read.Status, measured.Status]);
        Assert.Equal((missing.Location, missing.Page), (listed.Location, listed.Page));
        Assert.Equal((missing.Location, missing.Page), (read.Location, read.Page));
        Assert.Equal((unknown.Status, unknown.Location, unknown.Page), (measured.Status, measured.Location, measured.Page));
        Assert.Equal((string.Empty, "0"), (await world.ScalarAsync(Readings), await world.ScalarAsync(Kept)));
        Assert.Equal(HttpStatusCode.OK, (await AnswerAsync(host, HttpMethod.Get, ScreenPaths.Measurement, evaluator)).Status);
    }

    [DatabaseFact]
    public async Task DomainWithNoCampaignSaysSoAndOneWithNoLimitReadsNothing()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        await using var host = await StartAsync(world);
        await using var unlimited = await StartAsync(world, []);
        var evaluator = await EvaluatorAsync(world);

        var none = await AnswerAsync(host, HttpMethod.Get, ScreenPaths.Measurement, evaluator);
        var refused = await AnswerAsync(unlimited, HttpMethod.Get, ScreenPaths.Measurement, evaluator);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.ServiceUnavailable), (none.Status, refused.Status));
        Assert.Contains("Nenhuma campanha neste domínio.", none.Page, StringComparison.Ordinal);
        Assert.Equal(string.Empty, await world.ScalarAsync(Readings));
    }

    [Fact]
    public async Task WithNoDatabaseDeclaredTheHostSaysItCannot()
    {
        await using var host = await SessionedHost.StartAsync(services => services, MeasurementScreensEndpoint.Map, Token);

        using var read = await host.GetAsync(ScreenPaths.Measurement, host.Sessions.Open(7), encrypted: true, Token);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, read.StatusCode);
    }

    /// <summary>A campaign over three comments, each given to the two people, who read them alike.</summary>
    private static async Task<ReversalScreensWorld> ReadAlikeAsync()
    {
        var world = await ReversalScreensWorld.StartAsync();
        var typed = await CampaignReady.OfAsync(world);
        _ = typed.RemoveAll(field => field.Key == CampaignTyped.PairField);
        typed.Add(new(CampaignTyped.PairField, "100"));
        Assert.Equal(HttpStatusCode.SeeOther, (await world.PostAsync(ScreenPaths.Campaign, typed)).Status);
        var second = await NumberAsync(world, "SELECT id::text FROM public.person WHERE name = 'zqx-anotadora-b'");
        var first = await NumberAsync(world, "SELECT min(item_id)::text FROM content.campaign_item");
        foreach (var (item, person) in Enumerable.Range(0, 3).SelectMany(at => new[] { (first + at, ReversalScreensWorld.Annotator), (first + at, second) }))
        {
            _ = await SeededAnnotations.RecordAsync(world.Submissions.DataSource, SubmissionWorld.Domain, person, item);
        }

        return world;
    }

    private static Task<long> EvaluatorAsync(ReversalScreensWorld world) => PersonAsync(world, Evaluator, ProgressScreen.Evaluation);

    /// <summary>A new person who holds the function given in the domain of the campaign, and no other.</summary>
    private static async Task<long> PersonAsync(ReversalScreensWorld world, string name, string function)
    {
        await world.Submissions.Database.RunAsOwnerAsync($"INSERT INTO public.person (name, function_name) VALUES ('{name}', '{function}')");
        var person = await NumberAsync(world, $"SELECT id::text FROM public.person WHERE name = '{name}'");
        await SeededGrants.GrantAsync(world.Submissions.Database, person, SubmissionWorld.NameOf(SubmissionWorld.Domain), function);
        return person;
    }

    private static Task<string> CampaignAsync(ReversalScreensWorld world) => world.ScalarAsync("SELECT max(id)::text FROM content.campaign");

    private static async Task<long> NumberAsync(ReversalScreensWorld world, string query) => long.Parse(await world.ScalarAsync(query), CultureInfo.InvariantCulture);

    private static Task<SessionedHost> StartAsync(ReversalScreensWorld world, Dictionary<string, int>? limits = null)
    {
        var source = world.Submissions.DataSource;
        return SessionedHost.StartAsync(
            services => services
                .AddSingleton(new ServiceCollection().AddSingleton(source).BuildServiceProvider())
                .AddSingleton(provider => new OperatorAdministration(
                    new PersonRegistry(source), new PersonCredentials(source, new PasswordDerivation(1)), provider.GetRequiredService<SessionStore>(), new PersonNotices(source)))
                .AddSingleton<DomainGrants>(new RegisteredDomainGrants(source)).AddSingleton(new DomainListing(source))
                .AddSingleton(new Campaigns(source, TimeProvider.System, CampaignDraws.Drawing))
                .AddSingleton(new Measurements(source, TimeProvider.System, CampaignReadingsMeasure.Measure, ToldMeasurement.Telling))
                .AddSingleton(new MeasurementLimits(limits ?? new Dictionary<string, int> { [SubmissionWorld.NameOf(SubmissionWorld.Domain)] = 1 }, new Dictionary<string, int>())),
            routes =>
            {
                ScreenGate.Use((IApplicationBuilder)routes);
                MeasurementScreensEndpoint.Map(routes);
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
