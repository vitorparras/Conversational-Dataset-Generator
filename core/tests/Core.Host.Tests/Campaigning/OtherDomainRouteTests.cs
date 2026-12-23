using System.Globalization;
using System.Net;
using Core.Annotation;
using Core.Annotation.Suggesting;
using Core.Host.Campaigning;
using Core.Host.Endpoints;
using Core.Host.Marking;
using Core.Host.Operators;
using Core.Host.Screens;
using Core.Host.Tests.Submissions;
using Core.Persistence.Content;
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

/// <summary>
/// The agreement of a domain asked for by its address by who holds the right function in another domain alone: the campaign, the progress, the measurement, the opinion and the arbitration
/// answer as what does not exist does, nothing says that it exists elsewhere, and nothing sent is written.
/// </summary>
[Trait("Category", "Database")]
public sealed class OtherDomainRouteTests
{
    private const string Missing = "/zqx-nao-existe-1533";
    private const string Nowhere = "zqx-dominio-que-nao-existe";

    /// <summary>What the acts sent would write, and the chain, which keeps a trace of every one of them.</summary>
    private const string Written =
        "SELECT (SELECT count(*) FROM content.campaign) || '|' || (SELECT count(*) FROM content.campaign WHERE closed_at IS NOT NULL) || '|' || (SELECT count(*) FROM content.assignment) || '|' "
        + "|| (SELECT count(*) FROM content.measurement) || '|' || (SELECT count(*) FROM content.readiness_opinion) || '|' || (SELECT count(*) FROM content.resolution) || '|' "
        + "|| (SELECT count(*) FROM content.published_count) || '|' || (SELECT count(*) FROM public.custody_event)";

    private static readonly string There = SubmissionWorld.NameOf(SubmissionWorld.Domain);

    private static readonly string Here = SubmissionWorld.NameOf(SubmissionWorld.OtherDomain);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task AddressOfWhatIsOfAnotherDomainAnswersAsOneThatDoesNotExist()
    {
        await using var world = await DivergedAsync();
        await using var host = await StartAsync(world);
        var (campaign, batch, divergence) = (await NumberAsync(world, "campaign"), await NumberAsync(world, "ingestion_batch"), await NumberAsync(world, "divergence"));
        (string Function, Func<long, string> At, long Id)[] addresses =
        [
            (ProgressScreen.Evaluation, ScreenPaths.MeasurementOf, campaign),
            (ProgressScreen.Evaluation, id => string.Create(CultureInfo.InvariantCulture, $"{ScreenPaths.Progress}?{ProgressScreen.BatchKey}={id}"), batch),
            (PersonFunctions.Arbitration, ScreenPaths.DivergenceOf, divergence),
        ];

        foreach (var (function, at, id) in addresses)
        {
            var ofTheDomain = await GetAsync(host, at(id), await PersonAsync(world, function, There));
            var elsewhere = await PersonAsync(world, function, Here);
            var before = await world.ScalarAsync(Written);

            var reached = await GetAsync(host, at(id), elsewhere);
            var none = await GetAsync(host, at(id + 1_000_000), elsewhere);
            var missing = await GetAsync(host, Missing, elsewhere);

            Assert.Equal(HttpStatusCode.OK, ofTheDomain.Status);
            Assert.Equal(HttpStatusCode.NotFound, reached.Status);
            AssertAlike(none, reached);
            AssertAlike(missing, reached);
            Assert.DoesNotContain(There, reached.Page, StringComparison.Ordinal);
            Assert.Equal(before, await world.ScalarAsync(Written));
        }
    }

    [DatabaseFact]
    public async Task DomainNotGrantedInTheAddressAnswersAsOneThatDoesNotExist()
    {
        await using var world = await DivergedAsync();
        await using var host = await StartAsync(world);
        (string Function, string Route)[] screens =
        [
            (PersonFunctions.Curation, ScreenPaths.Campaign), (PersonFunctions.Curation, ScreenPaths.CampaignNew), (PersonFunctions.Curation, ScreenPaths.CampaignClose),
            (ProgressScreen.Evaluation, ScreenPaths.Progress), (ProgressScreen.Evaluation, ScreenPaths.Measurement), (ProgressScreen.Evaluation, ScreenPaths.Opinion), (PersonFunctions.Curation, ScreenPaths.Opinion),
            (PersonFunctions.Arbitration, ScreenPaths.Divergences),
        ];

        foreach (var (function, route) in screens)
        {
            var elsewhere = await PersonAsync(world, function, Here);

            var reached = await GetAsync(host, $"{route}?{DomainPicker.Field}={There}", elsewhere);
            var none = await GetAsync(host, $"{route}?{DomainPicker.Field}={Nowhere}", elsewhere);

            AssertAlike(none, reached);
            Assert.DoesNotContain(There, reached.Page, StringComparison.Ordinal);
        }
    }

    [DatabaseFact]
    public async Task ActOnWhatIsOfAnotherDomainAnswersAsOnWhatDoesNotExistAndWritesNothing()
    {
        await using var world = await DivergedAsync();
        await using var host = await StartAsync(world);
        var (campaign, divergence) = (await NumberAsync(world, "campaign"), await NumberAsync(world, "divergence"));
        (string Function, Func<long, string> At, Func<long, (string Field, string Value)[]> Form, long Id, HttpStatusCode Answer)[] acts =
        [
            (PersonFunctions.Curation, _ => ScreenPaths.CampaignClose, id => [(CampaignCloseScreen.CampaignField, Text(id))], campaign, HttpStatusCode.SeeOther),
            (ProgressScreen.Evaluation, _ => ScreenPaths.MeasurementNew, id => [(MeasurementScreen.CampaignField, Text(id))], campaign, HttpStatusCode.NotFound),
            (ProgressScreen.Evaluation, _ => ScreenPaths.OpinionNew, id => [(OpinionScreen.CampaignField, Text(id))], campaign, HttpStatusCode.NotFound),
            (PersonFunctions.Arbitration, ScreenPaths.DivergenceOf,
                _ => [(MaterialText.ActKey, DivergenceScreen.RecordAct), (DivergenceScreen.DecisionField, "1"), (DivergenceScreen.MotiveField, "zqx-motivo")], divergence, HttpStatusCode.NotFound),
        ];

        foreach (var (function, at, form, id, answer) in acts)
        {
            var elsewhere = await PersonAsync(world, function, Here);
            var before = await world.ScalarAsync(Written);

            var reached = await PostAsync(host, at(id), elsewhere, form(id));
            var none = await PostAsync(host, at(id + 1_000_000), elsewhere, form(id + 1_000_000));

            Assert.Equal(answer, reached.Status);
            AssertAlike(none, reached);
            Assert.DoesNotContain(There, reached.Page, StringComparison.Ordinal);
            Assert.Equal(before, await world.ScalarAsync(Written));
        }
    }

    [DatabaseFact]
    public async Task CampaignDeclaredWithThePeopleOfAnotherDomainOpensNothingAndDoesNotSayTheyExist()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var typed = await CampaignReady.OfAsync(world);
        // The world grants its first annotator every domain; here nobody declared annotates in the one who asks works in.
        await SeededGrants.RevokeAsync(world.Submissions.Database, ReversalScreensWorld.Annotator, Here);
        await using var host = await StartAsync(world);
        var elsewhere = await PersonAsync(world, PersonFunctions.Curation, Here);
        var before = await world.ScalarAsync(Written);

        var reached = await PostAsync(host, ScreenPaths.Campaign, elsewhere, [.. typed.Select(field => (field.Key, field.Value))]);
        var none = await PostAsync(host, ScreenPaths.Campaign, elsewhere, [.. typed.Select(field => (field.Key, field.Key == CampaignTyped.WhoField ? field.Value + "000000" : field.Value))]);
        var fromItsPage = await PostAsync(host, ScreenPaths.Campaign, elsewhere, [.. typed.Select(field => (field.Key, field.Value)), (ActiveDomain.Field, There)]);
        var fromNoPage = await PostAsync(host, ScreenPaths.Campaign, elsewhere, [.. typed.Select(field => (field.Key, field.Value)), (ActiveDomain.Field, Nowhere)]);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.Conflict), (reached.Status, fromItsPage.Status));
        AssertAlike(none, reached);
        AssertAlike(fromNoPage, fromItsPage);
        Assert.All([reached, fromItsPage], answer => Assert.DoesNotContain(There, answer.Page, StringComparison.Ordinal));
        Assert.DoesNotContain("zqx-anotadora-b", reached.Page, StringComparison.Ordinal);
        Assert.Equal(before, await world.ScalarAsync(Written));
    }

    /// <summary>A campaign open in the first domain, every item of it given to the two people, who read the first one into different categories.</summary>
    private static async Task<ReversalScreensWorld> DivergedAsync()
    {
        var world = await ReversalScreensWorld.StartAsync();
        var typed = (await CampaignReady.OfAsync(world)).Select(field => field.Key == CampaignTyped.PairField ? new(field.Key, "100") : field);
        Assert.Equal(HttpStatusCode.SeeOther, (await world.PostAsync(ScreenPaths.Campaign, typed)).Status);
        var source = world.Submissions.DataSource;
        var item = long.Parse(await world.ScalarAsync("SELECT min(item_id)::text FROM content.campaign_item"), CultureInfo.InvariantCulture);
        var second = long.Parse(await world.ScalarAsync("SELECT id::text FROM public.person WHERE name = 'zqx-anotadora-b'"), CultureInfo.InvariantCulture);
        foreach (var (person, category) in new[] { (ReversalScreensWorld.Annotator, "zqx-cat-a"), (second, "zqx-cat-b") })
        {
            var row = await SeededAnnotations.InOpenCampaignAsync(source, SeededAnnotations.Row(SubmissionWorld.Domain, person, item, category));
            Assert.Equal(AnnotationOutcome.Recorded, (await new Annotations(source, TimeProvider.System, DivergenceReading.Compare).RecordAsync(row, Token)).Outcome);
        }

        return world;
    }

    /// <summary>A new person who holds the function in the domain given, and in no other.</summary>
    private static async Task<long> PersonAsync(ReversalScreensWorld world, string function, string domain)
    {
        var name = $"zqx-pessoa-{Guid.NewGuid().ToString("N")[..8]}";
        await world.Submissions.Database.RunAsOwnerAsync($"INSERT INTO public.person (name, function_name) VALUES ('{name}', '{function}')");
        var person = long.Parse(await world.ScalarAsync($"SELECT id::text FROM public.person WHERE name = '{name}'"), CultureInfo.InvariantCulture);
        await SeededGrants.GrantAsync(world.Submissions.Database, person, domain, function);
        return person;
    }

    private static async Task<long> NumberAsync(ReversalScreensWorld world, string table) =>
        long.Parse(await world.ScalarAsync($"SELECT max(id)::text FROM content.{table}"), CultureInfo.InvariantCulture);

    private static string Text(long number) => number.ToString(CultureInfo.InvariantCulture);

    private static void AssertAlike(Reply none, Reply reached) => Assert.Equal((none.Status, none.Location, none.Page), (reached.Status, reached.Location, reached.Page));

    private static Task<SessionedHost> StartAsync(ReversalScreensWorld world)
    {
        var source = world.Submissions.DataSource;
        var limits = new Dictionary<string, int> { [There] = 1, [Here] = 1 };
        return SessionedHost.StartAsync(
            services => services
                .AddSingleton(new ServiceCollection().AddSingleton(source).BuildServiceProvider()).AddSingleton(TimeProvider.System)
                .AddSingleton(provider => new OperatorAdministration(
                    new PersonRegistry(source), new PersonCredentials(source, new PasswordDerivation(1)), provider.GetRequiredService<SessionStore>(), new PersonNotices(source)))
                .AddSingleton<DomainGrants>(new RegisteredDomainGrants(source)).AddSingleton(new DomainListing(source)).AddSingleton(world.Submissions.Taxonomies)
                .AddSingleton(provider => new MarkingDesk(provider.GetRequiredService<TaxonomiesInForce>(), SuggestionMechanism.Exercise, new MarkingForms(TimeProvider.System)))
                .AddSingleton(new Campaigns(source, TimeProvider.System, CampaignDraws.Drawing)).AddSingleton(new ProgressDesk(source, limits))
                .AddSingleton(new Measurements(source, TimeProvider.System, CampaignReadingsMeasure.Measure, ToldMeasurement.Telling))
                .AddSingleton(new ReadinessOpinions(source, TimeProvider.System, CampaignOpinion.Judge, CampaignReadingsMeasure.Measure, ToldMeasurement.Telling))
                .AddSingleton(new MeasurementLimits(limits, new Dictionary<string, int>())).AddSingleton(DivergenceDesk.Of),
            routes =>
            {
                ScreenGate.Use((IApplicationBuilder)routes);
                CampaignScreensEndpoint.Map(routes);
                ProgressScreensEndpoint.Map(routes);
                MeasurementScreensEndpoint.Map(routes);
                OpinionScreensEndpoint.Map(routes);
                DivergenceScreensEndpoint.Map(routes);
            },
            Token);
    }

    private static Task<Reply> GetAsync(SessionedHost host, string route, long person) => AnswerAsync(host, new HttpRequestMessage(HttpMethod.Get, new Uri(route, UriKind.Relative)), person);

    private static Task<Reply> PostAsync(SessionedHost host, string route, long person, (string Field, string Value)[] form) => AnswerAsync(
        host,
        new HttpRequestMessage(HttpMethod.Post, new Uri(route, UriKind.Relative)) { Content = new FormUrlEncodedContent(form.Select(field => KeyValuePair.Create(field.Field, field.Value))) },
        person);

    private static async Task<Reply> AnswerAsync(SessionedHost host, HttpRequestMessage asked, long person)
    {
        using var request = asked;
        request.Headers.Accept.ParseAdd(SampleReviewWorld.Browser);
        using var response = await host.SendAsync(request, host.Sessions.Open(person), encrypted: true, Token);
        return new Reply(response.StatusCode, response.Headers.Location?.OriginalString, WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(Token)));
    }
}
