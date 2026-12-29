using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Core.Annotation;
using Core.Boundary.Fake;
using Core.Boundary.Text;
using Core.Host.Endpoints;
using Core.Host.Operators;
using Core.Host.Review;
using Core.Host.Submissions;
using Core.Host.Tests.Submissions;
using Core.Ingestion.Sanitizing;
using Core.Persistence.Content;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Content.Reporting;
using Core.Persistence.Domains;
using Core.Persistence.Ingestion;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Keys;
using Core.Platform.Sessions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace Core.Host.Tests.Privacy;

/// <summary>
/// The reads of the material behind the real gates over one database (issue #106): two conversations with seeded senders and mentions submitted through the service, one batch reviewed and
/// approved, so that its items are in the collection, and one left with its sample under review; a request of reversal asked by the curator and one asked by another person of the
/// domain, neither authorized. The curator is granted the domain and holds no authorization of reversal, which is what the sweep reads as. The items are sanitized by steps older than the ones
/// in force, so that a rerun has items to queue and its confirmation is a page the sweep reads, and not a way back to the rerun.
/// </summary>
internal sealed partial class ReadSweepWorld : IAsyncDisposable
{
    /// <summary>The mention the recognition finds and the swap replaces, the original every item holds.</summary>
    internal const string Mention = "ZQX-FAKE-PERSON";

    private const int SampleSize = 2;

    private static readonly string[] Labels = ["texto-bruto/1/v1", "texto-bruto/2/v1", "mapa-reversao/1/v1", "mapa-reversao/2/v1"];

    private readonly NpgsqlDataSource held;

    private ReadSweepWorld(SubmissionWorld submissions, SessionedHost host, NpgsqlDataSource held, (long Curator, long Accepted, long Open) seeded)
    {
        Submissions = submissions;
        Host = host;
        this.held = held;
        (Curator, Accepted, Open) = seeded;
    }

    /// <summary>The originals seeded: the mention and the senders of the messages.</summary>
    internal static IReadOnlyList<string> Seeded { get; } = [Mention, "ZQXREMETENTEUM", "ZQXREMETENTEDOIS"];

    internal SubmissionWorld Submissions { get; }

    internal SessionedHost Host { get; }

    /// <summary>The person of the curation granted the domain, with no authorization of reversal.</summary>
    internal long Curator { get; }

    /// <summary>The batch reviewed and approved.</summary>
    internal long Accepted { get; }

    /// <summary>The batch whose sample is under review, which shows the texts.</summary>
    internal long Open { get; }

    /// <summary>The first item of the approved batch, the one the reversal was asked for.</summary>
    internal long Item { get; private set; }

    /// <summary>The person of the evaluation granted the domain, who reaches its counts and no text.</summary>
    internal long Evaluator { get; private set; }

    /// <summary>The request of reversal the curator asked, never authorized.</summary>
    internal long Reversal { get; private set; }

    /// <summary>The request of reversal another person of the domain asked for the second item, never authorized, which the curator reads for a decision.</summary>
    internal long OthersReversal { get; private set; }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>A world with both batches and the request of reversal.</summary>
    /// <param name="planted">Routes the test maps beside the ones of the host; none when it plants nothing.</param>
    /// <param name="submitting">What the submission route is given instead of the path every submission takes; none when it takes that path.</param>
    [SuppressMessage("Reliability", "CA2000", Justification = "The world takes the submissions, the source and the host it is given and lets go of them with itself.")]
    internal static async Task<ReadSweepWorld> StartAsync(Action<IEndpointRouteBuilder>? planted = null, Func<SubmissionIntake, SubmissionIntake>? submitting = null)
    {
        var submissions = await SubmissionWorld.CreateAsync(recognizer: new FakeRecognizer(), use: (new Sanitizer(RerunWorld.Before, new TextBoundaries()), null));
        await submissions.Database.RunAsOwnerAsync(
            "INSERT INTO public.person (name, function_name) VALUES ('zqx-curadora', 'Curadoria do acervo'), ('zqx-revisora', 'Curadoria do acervo'), ('zqx-avaliadora', 'Avaliação')",
            $"INSERT INTO public.derivation_label (label) VALUES {string.Join(", ", Labels.Select(label => $"('{label}')"))}");
        await submissions.Database.RunAsOwnerAsync(SeededGrants.FollowingTheRegistry);
        var people = await submissions.Database.FirstColumnAsOwnerAsync("SELECT id::text FROM public.person WHERE name IN ('zqx-curadora', 'zqx-revisora') ORDER BY name");
        var (curator, other) = (long.Parse(people[0], CultureInfo.InvariantCulture), long.Parse(people[1], CultureInfo.InvariantCulture));
        var accepted = await SubmittedAsync(submissions, "viu");
        var open = await SubmittedAsync(submissions, "ouviu");
        var held = NpgsqlDataSource.Create(submissions.Database.AppConnectionString);
        var host = await HostAsync(submissions, held, planted, submitting);
        var world = new ReadSweepWorld(submissions, host, held, (curator, accepted, open));
        await world.ReviewAsync(accepted, SampleSize, approve: true);
        await world.ReviewAsync(open, 1, approve: false);
        var items = await submissions.StoredAsync("SELECT id::text FROM content.item_text ORDER BY id");
        world.Item = long.Parse(items[0], CultureInfo.InvariantCulture);
        world.Evaluator = long.Parse((await submissions.Database.FirstColumnAsOwnerAsync("SELECT id::text FROM public.person WHERE name = 'zqx-avaliadora'"))[0], CultureInfo.InvariantCulture);
        world.Reversal = await world.AskReversalAsync(curator, 0, world.Item);
        world.OthersReversal = await world.AskReversalAsync(other, 1, long.Parse(items[1], CultureInfo.InvariantCulture));
        await world.ReportAsync(world.Item);
        world.Refusable = [await world.RefusableAsync("leu", SampleReviewWithheldRefusalTests.WithholdAt), await world.RefusableAsync("andou", SampleReviewRefusalTests.StripAt)];
        return world;
    }

    /// <summary>The first report of the domain, of the first word of the item given, written with no event since the sweep reads only its pages.</summary>
    private Task ReportAsync(long item) =>
        Submissions.Database.ExecuteAsSuperuserAsync(
            "ALTER TABLE content.personal_data_report DISABLE TRIGGER personal_data_report_is_of_who_annotates; "
            + "ALTER TABLE content.personal_data_report DISABLE TRIGGER personal_data_report_needs_event; "
            + "INSERT INTO content.personal_data_report (domain_id, item_id, span_start, span_end, span_unit, clearance, motive, reported_by) "
            + $"SELECT domain_id, item_id, 0, 3, 'code-point', max(id), 'name', {SubmissionWorld.Person} FROM content.item_cleared WHERE item_id = {item} GROUP BY domain_id, item_id; "
            + "ALTER TABLE content.personal_data_report ENABLE ALWAYS TRIGGER personal_data_report_is_of_who_annotates; "
            + "ALTER TABLE content.personal_data_report ENABLE ALWAYS TRIGGER personal_data_report_needs_event");

    /// <summary>The conversation of the sweep, which the batch tells apart by the verb given.</summary>
    /// <param name="verb">The verb of the messages.</param>
    internal static string Conversation(string verb) => SubmissionWorld.Messages(
        ("ZQXREMETENTEUM", $"{Mention}-1 {verb} zqxtexto"), ("ZQXREMETENTEDOIS", $"e {Mention}-1 saiu"), ("ZQXREMETENTEUM", $"{Mention}-2 {verb} de novo"));

    /// <summary>The addresses a pattern of the inventory is called at, with the batches, the item and the request of the world in place of its parameters.</summary>
    /// <param name="pattern">The pattern of a read the sweep calls.</param>
    internal IEnumerable<string> AddressesOf(string pattern) => pattern switch
    {
        _ when pattern.StartsWith("/lotes/{id:long}", StringComparison.Ordinal) =>
            [Filled(pattern, Accepted), Filled(pattern, Open), .. Refusable.Select(batch => Filled(pattern, batch))],
        "/reversao/autorizar/{id:long}" => [Filled(pattern, Reversal), Filled(pattern, OthersReversal)],
        _ when pattern.StartsWith("/reversao/", StringComparison.Ordinal) => [Filled(pattern, Reversal)],
        _ when pattern.StartsWith("/esvaziamento", StringComparison.Ordinal) => [pattern, $"{pattern}?item={Item}"],
        _ => [Filled(pattern, 1)],
    };

    /// <summary>What a read answers the curator, or the person given, with, asked as a browser asks or as a client of the interface does.</summary>
    /// <param name="address">The address read.</param>
    /// <param name="browser">Whether the read asks for a page.</param>
    /// <param name="person">The person who reads; the curator when none.</param>
    internal async Task<Reply> ReadAsync(string address, bool browser, long? person = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(address, UriKind.Relative));
        if (browser)
        {
            request.Headers.Accept.ParseAdd(SampleReviewWorld.Browser);
        }

        using var response = await Host.SendAsync(request, Host.Sessions.Open(person ?? Curator), encrypted: true, Token);
        return new Reply(response.StatusCode, response.Headers.Location?.OriginalString, WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(Token)));
    }

    /// <summary>A form posted by the curator as a browser posts it.</summary>
    internal Task<Reply> PostAsync(string route, params (string Name, string Value)[] fields) => PostAsAsync(Curator, route, fields);

    /// <summary>A form posted by the person given as a browser posts it.</summary>
    internal async Task<Reply> PostAsAsync(long person, string route, (string Name, string Value)[] fields)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(route, UriKind.Relative))
        {
            Content = new FormUrlEncodedContent(fields.Select(field => new KeyValuePair<string, string>(field.Name, field.Value))),
        };
        request.Headers.Accept.ParseAdd(SampleReviewWorld.Browser);
        using var response = await Host.SendAsync(request, Host.Sessions.Open(person), encrypted: true, Token);
        return new Reply(response.StatusCode, response.Headers.Location?.OriginalString, WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(Token)));
    }

    /// <summary>A conversation file submitted by the curator through the form of the screen, and the page of its answer.</summary>
    /// <param name="conversation">The file.</param>
    [SuppressMessage("Reliability", "CA2000", Justification = "The form takes the parts it is given and lets go of them with itself.")]
    internal async Task<Reply> SubmitAsync(string conversation)
    {
        using var form = new MultipartFormDataContent
        {
            { new StringContent(SubmissionWorld.Domain.ToString(CultureInfo.InvariantCulture)), "domain" },
            { new StringContent("conversation"), "declaredForm" },
            { new StringContent(SubmissionWorld.Format), "sourceFormat" },
            { new StringContent(SubmissionWorld.Loosest), "condition" },
            { new StringContent("true"), "originUnknown" },
            { new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes(conversation)), "file", "conversa.json" },
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(ScreenPaths.BatchNew, UriKind.Relative)) { Content = form };
        using var response = await Host.SendAsync(request, Host.Sessions.Open(Curator), encrypted: true, Token);
        return new Reply(response.StatusCode, null, WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(Token)));
    }

    public async ValueTask DisposeAsync()
    {
        await Host.DisposeAsync();
        await held.DisposeAsync();
        await Submissions.DisposeAsync();
    }

    [GeneratedRegex("(PESSOA|LUGAR|ORGANIZACAO)_[0-9]{8}")]
    internal static partial Regex Marker();

    private static string Filled(string pattern, long id) =>
        pattern.Replace("{id:long}", id.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal).Replace("{place:int}", "1", StringComparison.Ordinal)
            .Replace("{finding:long}", "1", StringComparison.Ordinal).Replace("{id}", "1", StringComparison.Ordinal);

    private static async Task<long> SubmittedAsync(SubmissionWorld submissions, string verb)
    {
        var outcome = await submissions.SubmitAsync(SubmissionWorld.Request(Conversation(verb)));
        Assert.Equal(SubmissionKind.Done, outcome.Kind);
        return outcome.Batch!.Value;
    }

    private static Task<SessionedHost> HostAsync(SubmissionWorld submissions, NpgsqlDataSource held, Action<IEndpointRouteBuilder>? planted, Func<SubmissionIntake, SubmissionIntake>? submitting)
    {
        var source = submissions.DataSource;
        var conditions = OriginConditions.Of([SubmissionWorld.Strictest, "zqx_media", SubmissionWorld.Loosest]);
        var service = submitting is null
            ? submissions.Service
            : new SubmissionService(
                submitting(SubmissionWorld.Intake(1_000_000, conditions, submissions.Content, source, recognizer: new FakeRecognizer())), submissions.Batches, source, NullLogger.Instance);
        return SessionedHost.StartAsync(
            services => services
                .AddSingleton(new ServiceCollection().AddSingleton(source).AddSingleton<IMasterKeySource>(new SweepKeySource()).BuildServiceProvider())
                .AddSingleton(provider => new OperatorAdministration(
                    new PersonRegistry(source), new PersonCredentials(source, new PasswordDerivation(1)), provider.GetRequiredService<SessionStore>(), new PersonNotices(source)))
                .AddSingleton(new BatchRegister(held)).AddSingleton<RunningSubmissions>().AddSingleton(new BatchCounts(held)).AddSingleton(new DomainListing(held)).AddSingleton(new ItemListing(held)).AddSingleton(new PersonRegistry(held))
                .AddSingleton(new PersonalDataReports(held, TimeProvider.System)).AddSingleton(new ItemReports(held, TimeProvider.System)).AddSingleton(new WorkList(source, TimeSpan.FromDays(7)))
                .AddSingleton(provider => SampleReviewParts.DeskOf(provider, new Dictionary<string, string>
                {
                    ["Ingestion:Conditions"] = string.Join(',', SubmissionWorld.Strictest, "zqx_media", SubmissionWorld.Loosest),
                    ["Ingestion:ReviewSampleSize"] = SampleSize.ToString(CultureInfo.InvariantCulture),
                }))
                .AddSingleton(SubmissionServiceHolder.Of(service, 1_000_000)).AddSingleton(new TaxonomiesInForce())
                .AddSingleton(new ProgressDesk(held, new Dictionary<string, int> { [SubmissionWorld.NameOf(SubmissionWorld.Domain)] = 1 }))
                .AddSingleton<DomainGrants>(new GrantsByName(SubmissionWorld.NameOf(SubmissionWorld.Domain))),
            routes =>
            {
                ScreenFailure.Use((IApplicationBuilder)routes);
                ScreenGate.Use((IApplicationBuilder)routes);
                BatchRoutes.Map(routes);
                ReportScreensEndpoint.Map(routes);
                EmptyingScreensEndpoint.Map(routes);
                ProgressScreensEndpoint.Map(routes);
                planted?.Invoke(routes);
            },
            Token);
    }

    private async Task ReviewAsync(long batch, int places, bool approve)
    {
        Assert.Equal(HttpStatusCode.SeeOther, (await PostAsync($"/lotes/{batch}/amostra")).Status);
        for (var place = 1; place <= places; place++)
        {
            Assert.Equal(HttpStatusCode.SeeOther, (await PostAsync($"{SampleReviewWorld.RouteOf(batch)}/itens/{place}/revisado")).Status);
        }

        if (approve)
        {
            Assert.Equal(HttpStatusCode.SeeOther, (await PostAsync(SampleReviewWorld.ApproveRouteOf(batch))).Status);
        }
    }

    /// <summary>The request of reversal the person given asks for the item given, at the position given among the items, for the first marker of its text.</summary>
    private async Task<long> AskReversalAsync(long person, int position, long item)
    {
        var texts = await SealedColumns.OpenedAsync(Submissions, ContentColumns.PseudonymizedText, "item_text");
        var sent = await PostAsAsync(
            person, "/reversao/pedir",
            [("item", item.ToString(CultureInfo.InvariantCulture)), ("marcador", Marker().Match(texts[position]).Value), ("prazo", "7"), ("motivo", "zqx-motivo-sintetico"),
                ("uso", "zqx-uso-sintetico")]);
        Assert.Equal(HttpStatusCode.SeeOther, sent.Status);
        var id = (sent.Location ?? throw new InvalidOperationException("The answer leads nowhere."))["/reversao/meus-pedidos/".Length..].Split('?')[0];
        return long.Parse(id, CultureInfo.InvariantCulture);
    }

    /// <summary>The key of the installation, the same the submissions seal with, for the desk of reversal to read the maps.</summary>
    private sealed class SweepKeySource : IMasterKeySource
    {
        public string Origin => "zqx-test";

        public Task<MasterKeyReading> ReadAsync(CancellationToken cancellationToken)
        {
            var key = Enumerable.Range(0, MasterKey.Length).Select(index => (byte)(0x5A ^ ((index * 29) + 3))).ToArray();
            var secret = Enumerable.Range(0, MasterKey.Length).Select(index => (byte)(0xA7 ^ ((index * 31) + 11))).ToArray();
            return Task.FromResult(MasterKeyReading.FromBytes(key, DerivationLabels.Of(Labels), CustodyEpochs.Of(new Dictionary<int, byte[]> { [1] = secret }), "zqx-test"));
        }
    }
}
