using System.Globalization;
using System.Net;
using AngleSharp.Html.Parser;
using Core.Export.Writing;
using Core.Host.Campaigning;
using Core.Host.Endpoints;
using Core.Host.Operators;
using Core.Host.Releasing;
using Core.Host.Screens;
using Core.Host.Tests.Campaigning;
using Core.Host.Tests.Submissions;
using Core.Persistence.Content;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Content.Measuring;
using Core.Persistence.Content.Opinions;
using Core.Persistence.Content.Reporting;
using Core.Persistence.Custody;
using Core.Persistence.Domains;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Keys;
using Core.Platform.Sessions;
using Core.Tests.Support.Custody;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Core.Host.Tests.Releasing;

/// <summary>
/// A campaign of the first domain read whole by two people who agree, measured, closed and with an opinion that says ready, and the screens of the request to export over it, with the parts of the
/// root and the real gate.
/// </summary>
internal sealed class ReleaseWorld : IAsyncDisposable
{
    private const string ShiftLabel = "deslocamento-datas/1/v1";

    /// <summary>Every category of the taxonomy of the world, one for each item, so that none is below the limit.</summary>
    private static readonly string[] Categories = ["zqx-cat-a", "zqx-cat-a1", "zqx-cat-b"];

    private readonly RecordedLog log;
    private readonly IReadOnlyList<KeyValuePair<string, string>> declared;
    private SessionedHost host;

    private ReleaseWorld(ReversalScreensWorld inner, SessionedHost host, LabelledKey key, RecordedLog log, IReadOnlyList<KeyValuePair<string, string>> declared)
    {
        Inner = inner;
        this.host = host;
        Key = key;
        this.log = log;
        this.declared = declared;
    }

    internal ReversalScreensWorld Inner { get; }

    /// <summary>The key the screens read, which can be lost, or have something happen just before it is read.</summary>
    internal LabelledKey Key { get; }

    /// <summary>The lines the host logged, of every level.</summary>
    internal IReadOnlyList<string> Logged => log.Lines;

    /// <summary>What gathers a set, with the parts of the root.</summary>
    internal ReleaseSelections Selections => host.Services.GetRequiredService<ReleaseSelections>();

    /// <summary>What the host tells of the productions.</summary>
    internal ReleaseProgress Progress => host.Services.GetRequiredService<ReleaseProgress>();

    /// <summary>Every label the key of the domain needs, the one of the shift included.</summary>
    internal static IReadOnlyList<string> Labels => [.. ReversalScreensWorld.Labels, ShiftLabel];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>Starts the world.</summary>
    /// <param name="first">What the first item says.</param>
    internal static async Task<ReleaseWorld> StartAsync(string first = "zqx um")
    {
        var inner = await ReversalScreensWorld.StartAsync();
        List<KeyValuePair<string, string>> declared = [.. (await CampaignReady.OfAsync(inner, first)).Select(field => field.Key switch
        {
            CampaignTyped.PairField => new(field.Key, "100"),
            CampaignTyped.RepeatField => new(field.Key, "0"),
            _ => field
        })];
        AssertStatus(HttpStatusCode.SeeOther, await inner.PostAsync(ScreenPaths.Campaign, declared));
        await AnnotateAsync(inner);
        await JudgeAsync(inner);
        await inner.Submissions.Database.RunAsOwnerAsync($"INSERT INTO public.derivation_label (label) VALUES ('{ShiftLabel}')");
        var log = new RecordedLog();
        await DrawShiftAsync(inner, log);
        var key = new LabelledKey();
        return new ReleaseWorld(inner, await HostAsync(inner, log, key), key, log, declared);
    }

    /// <summary>Starts the host again, with another legal basis declared.</summary>
    internal async Task DeclareAsync(string legalBasis)
    {
        await host.DisposeAsync();
        host = await HostAsync(Inner, log, Key, legalBasis);
    }

    /// <summary>The identifier of the campaign opened last.</summary>
    internal async Task<long> CampaignAsync() => Number(await Inner.ScalarAsync("SELECT max(id)::text FROM content.campaign"));

    /// <summary>Opens another campaign, over the items of the first, which nobody is left to pair, and two new ones, which are what a pair can come from.</summary>
    internal async Task OpenAnotherAsync()
    {
        _ = await Inner.UnassignedAsync("comment", ("zqx quatro", null), ("zqx cinco", null));
        var typed = await CampaignReady.ReviewedAsync(
            Inner,
            [
                .. declared.Where(field => field.Key is not (CampaignTyped.VersionField or CampaignTyped.ItemsField or CampaignTyped.PairField)),
                new(CampaignTyped.PairField, "40")
            ]);
        AssertStatus(HttpStatusCode.SeeOther, await Inner.PostAsync(ScreenPaths.Campaign, typed));
    }

    /// <summary>Holds the status of an answer and, when it is another, tells what the page says.</summary>
    internal static void AssertStatus(HttpStatusCode expected, Reply answer)
    {
        if (answer.Status != expected)
        {
            Assert.Fail($"Expected {expected}, answered {answer.Status}: {new HtmlParser().ParseDocument(answer.Page).QuerySelector("main")?.TextContent}");
        }
    }

    /// <summary>Takes the text of the first item of the first campaign away, so that its set is no longer the one the opinion is of.</summary>
    internal async Task EmptyOneAsync()
    {
        var item = Number(await Inner.ScalarAsync("SELECT min(item_id)::text FROM content.campaign_item"));
        var emptied = await new ContentEmptier(Inner.Submissions.DataSource).EmptyAsync(
            new ItemEmptying(ContentActor.Person(Inner.Curator), SubmissionWorld.Domain, item, EmptyingMotive.ContractRequirement, "PROT-2026/0042"), Token);
        Assert.Equal(EmptyingOutcome.Emptied, emptied.Outcome);
    }

    /// <summary>Opens a report of personal data on the first item of the first campaign.</summary>
    internal Task ReportOneAsync() => Inner.Submissions.Database.ExecuteAsSuperuserAsync(
        "ALTER TABLE content.personal_data_report DISABLE TRIGGER ALL; INSERT INTO content.personal_data_report (domain_id, item_id, span_start, span_end, span_unit, clearance, motive, reported_by) "
        + $"SELECT domain_id, item_id, 0, 3, 'code-point', id, 'name', {Inner.Curator} FROM content.item_cleared WHERE item_id = (SELECT min(item_id) FROM content.campaign_item)");

    /// <summary>Opens a session of the person, for the answers that share it.</summary>
    internal string Enter(long person) => host.Sessions.Open(person);

    /// <summary>What the host answers, in a session of its own unless one is given.</summary>
    internal async Task<Reply> AnswerAsync(HttpMethod method, string route, long person, IEnumerable<KeyValuePair<string, string>>? form = null, string? session = null)
    {
        using var request = new HttpRequestMessage(method, new Uri(route, UriKind.Relative)) { Content = form is null ? null : new FormUrlEncodedContent(form) };
        request.Headers.Accept.ParseAdd(SampleReviewWorld.Browser);
        using var response = await host.SendAsync(request, session ?? Enter(person), encrypted: true, Token);
        return new Reply(response.StatusCode, response.Headers.Location?.OriginalString, WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(Token)));
    }

    /// <summary>Takes the file of an export, and answers all that came with it.</summary>
    internal async Task<Taken> TakeAsync(long request, long person)
    {
        using var asked = new HttpRequestMessage(HttpMethod.Post, new Uri(ScreenPaths.ReleaseOf(ScreenPaths.ReleaseRetrieve, request), UriKind.Relative)) { Content = new FormUrlEncodedContent([]) };
        asked.Headers.Accept.ParseAdd(SampleReviewWorld.Browser);
        using var response = await host.SendAsync(asked, host.Sessions.Open(person), encrypted: true, Token);
        return new Taken(
            response.StatusCode,
            await response.Content.ReadAsByteArrayAsync(Token),
            response.Content.Headers.ContentType?.MediaType,
            response.Content.Headers.ContentDisposition?.ToString(),
            response.Headers.CacheControl?.ToString());
    }

    public async ValueTask DisposeAsync()
    {
        await host.DisposeAsync();
        log.Dispose();
        await Inner.DisposeAsync();
    }

    /// <summary>The two people read every item alike, each item into a category of its own.</summary>
    private static async Task AnnotateAsync(ReversalScreensWorld world)
    {
        var source = world.Submissions.DataSource;
        var annotations = new Annotations(source, TimeProvider.System, DivergenceReading.Compare);
        var items = (await world.ScalarAsync("SELECT string_agg(item_id::text, ',' ORDER BY item_id) FROM content.campaign_item")).Split(',').Select(Number).ToList();
        var second = Number(await world.ScalarAsync("SELECT id::text FROM public.person WHERE name = 'zqx-anotadora-b'"));
        foreach (var (item, place) in items.Select((item, place) => (item, place)))
        {
            foreach (var person in new[] { ReversalScreensWorld.Annotator, second })
            {
                var row = await SeededAnnotations.InOpenCampaignAsync(source, SeededAnnotations.Row(SubmissionWorld.Domain, person, item, Categories[place]));
                Assert.Equal(AnnotationOutcome.Recorded, (await annotations.RecordAsync(row, Token)).Outcome);
            }
        }
    }

    /// <summary>Measures the campaign, closes it and gives the opinion, which says ready.</summary>
    private static async Task JudgeAsync(ReversalScreensWorld world)
    {
        var source = world.Submissions.DataSource;
        var campaign = Number(await world.ScalarAsync("SELECT max(id)::text FROM content.campaign"));
        var evaluates = new CampaignAct(SubmissionWorld.Domain, await PersonAsync(world, "zqx-avaliadora", ProgressScreen.Evaluation, SubmissionWorld.Domain));
        var measured = await new Measurements(source, TimeProvider.System, CampaignReadingsMeasure.Measure, ToldMeasurement.Telling)
            .MeasureAsync(evaluates, new MeasurementRequest([campaign], EveryReplicated: false, 1), Token);
        Assert.Equal(MeasurementOutcome.Kept, measured.Outcome);
        var closed = await new Campaigns(source, TimeProvider.System, CampaignDraws.Drawing).CloseAsync(new CampaignAct(SubmissionWorld.Domain, world.Curator), campaign, Token);
        Assert.Equal(CampaignOutcome.Done, closed.Outcome);
        var given = await new ReadinessOpinions(source, TimeProvider.System, CampaignOpinion.Judge, CampaignReadingsMeasure.Measure, ToldMeasurement.Telling)
            .IssueAsync(evaluates, campaign, 1, Token);
        Assert.Equal(OpinionOutcome.Done, given);
    }

    private static async Task DrawShiftAsync(ReversalScreensWorld world, RecordedLog log)
    {
        using var loggers = new LoggerFactory([log]);
        using var drawing = new DateShiftDrawing(world.Submissions.DataSource, new LabelledKey(), loggers.CreateLogger<DateShiftDrawing>());
        await drawing.StartAsync(Token);
        await drawing.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(30), Token);
        Assert.Equal("1", await world.ScalarAsync("SELECT count(*)::text FROM content.date_shift"));
    }

    internal static async Task<long> PersonAsync(ReversalScreensWorld world, string name, string function, int domain)
    {
        await world.Submissions.Database.RunAsOwnerAsync($"INSERT INTO public.person (name, function_name) VALUES ('{name}', '{function}')");
        var person = Number(await world.ScalarAsync($"SELECT id::text FROM public.person WHERE name = '{name}'"));
        await SeededGrants.GrantAsync(world.Submissions.Database, person, SubmissionWorld.NameOf(domain), function);
        return person;
    }

    private static Task<SessionedHost> HostAsync(ReversalScreensWorld world, RecordedLog log, LabelledKey key, string legalBasis = DatasetSheet.DefaultLegalBasis)
    {
        var source = world.Submissions.DataSource;
        var domain = SubmissionWorld.NameOf(SubmissionWorld.Domain);
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [AdmissionConfiguration.ConditionsPath] = string.Join(',', TestConditions.Known.Names),
            [ReleaseConfiguration.MinimumItemsPath] = $"{domain}=2",
            [ReleaseConfiguration.MinimumOfEachPath] = $"{domain}=1",
            [ReleaseConfiguration.LargestRatioPath] = $"{domain}=5",
            [ReleaseConfiguration.LegalBasisPath] = legalBasis,
            [SealConfiguration.SituationPath] = nameof(SealSituation.Manual)
        };
        return SessionedHost.StartAsync(
            services =>
            {
                CompositionRoot.AddReleasing(services, values);
                return services
                    .AddSingleton(new ServiceCollection().AddSingleton(source).AddSingleton<IMasterKeySource>(key).BuildServiceProvider())
                    .AddSingleton<ILoggerProvider>(log).AddSingleton(TimeProvider.System).AddSingleton(StartupVersions.Of(Array.Empty<object>()))
                    .AddSingleton(new PersonalDataReports(source, TimeProvider.System)).AddSingleton(new Annotations(source, TimeProvider.System, DivergenceReading.Compare))
                    .AddSingleton(provider => new OperatorAdministration(
                        new PersonRegistry(source), new PersonCredentials(source, new PasswordDerivation(1)), provider.GetRequiredService<SessionStore>(), new PersonNotices(source)))
                    .AddSingleton<DomainGrants>(new RegisteredDomainGrants(source)).AddSingleton(new DomainListing(source)).AddSingleton(world.Submissions.Taxonomies)
                    .AddSingleton(new AccessSeries(source));
            },
            routes =>
            {
                ScreenGate.Use((IApplicationBuilder)routes);
                ReleaseScreensEndpoint.Map(routes);
                TamperingEndpoint.Map(routes);
                EventsScreensEndpoint.Map(routes);
            },
            Token);
    }

    private static long Number(string text) => long.Parse(text, CultureInfo.InvariantCulture);

    /// <summary>The synthetic key of the host tests, with the label of the shift of the first domain.</summary>
    internal sealed class LabelledKey : IMasterKeySource
    {
        public string Origin => "zqx-test";

        /// <summary>Whether the key cannot be read from now on.</summary>
        internal bool IsLost { get; set; }

        /// <summary>The label that is not loaded; none when every one is.</summary>
        internal string? Unloaded { get; set; }

        /// <summary>What happens, once, just before the key is read again.</summary>
        internal Func<Task>? BeforeNextReading { get; set; }

        public async Task<MasterKeyReading> ReadAsync(CancellationToken cancellationToken)
        {
            var before = BeforeNextReading;
            BeforeNextReading = null;
            await (before?.Invoke() ?? Task.CompletedTask);
            if (IsLost)
            {
                return MasterKeyReading.Absent(Origin);
            }

            var epochs = CustodyEpochs.Of(new Dictionary<int, byte[]> { [1] = CustodyFiles.SyntheticEpoch(1) });
            return MasterKeyReading.FromBytes(SubmissionWorld.KeyBytes(), DerivationLabels.Of([.. Labels.Where(label => label != Unloaded)]), epochs, Origin);
        }
    }
}
