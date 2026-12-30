using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using Core.Annotation;
using Core.Annotation.Suggesting;
using Core.Boundary.Contracts;
using Core.Host.Campaigning;
using Core.Host.Domains;
using Core.Host.Endpoints;
using Core.Host.Marking;
using Core.Host.Operators;
using Core.Host.Tests.Analysis;
using Core.Host.Tests.Annotation;
using Core.Host.Tests.Submissions;
using Core.Persistence.Content;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Glossary;
using Core.Persistence.Content.Reporting;
using Core.Persistence.Content.Writing;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Custody.Verification;
using Core.Persistence.Domains;
using Core.Persistence.Ingestion;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Keys;
using Core.Platform.Sessions;
using Core.Platform.Startup;
using Core.Tests.Support.Annotation;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Core.Host.Tests;

/// <summary>
/// The screens of the request to reverse a marker and of its authorization (issues 614 and 615) behind the real gates, the real routes and the desk the root registers, over a database of their
/// own: two people of the curation of the first domain, the first of them granted the second after it, one of the curation of the second, and the person who annotates, granted the first.
/// The key is read by the root, from a source of the test that holds the labels of the map; the clock is the world's, so that the test sets the day.
/// </summary>
internal sealed class ReversalScreensWorld : IAsyncDisposable
{
    /// <summary>The event the last act wrote: what it points to, the step, the reason, the reference, who acted and whether it was written just now.</summary>
    internal const string LastEvent =
        "SELECT item_kind || '|' || item_id || '|' || step || '|' || reason || '|' || coalesce(reference, '') || '|' || actor_person_id || '|' "
        + "|| (occurred_at > now() - interval '1 minute') FROM public.custody_event ORDER BY sequence DESC LIMIT 1";

    internal const string CountRequests = "SELECT count(*)::text FROM content.reversal_request";

    internal const string CountAuthorizations = "SELECT count(*)::text FROM content.reversal_authorization";

    internal const string CountEvents = "SELECT count(*)::text FROM public.custody_event";

    /// <summary>The original every item of the world stands its marker for, sealed in its map and shown only by a revelation.</summary>
    internal const string Original = "zqx-original-sintetico-48291307";

    /// <summary>The grants of the curation the gate of the world reads, written as the database holds them, the third curating in the other domain alone; the annotator holds the grant the registry gave.</summary>
    private const string Grants =
        "INSERT INTO public.domain_grant (person_id, domain_id, expires_at, purpose, term_reference, function_name) "
        + "SELECT id, CASE name WHEN 'zqx-curadora-b' THEN 2 ELSE 1 END, now() + interval '30 days', 'zqx-finalidade: os testes', 'zqx-termo/1', function_name "
        + "FROM public.person WHERE active AND name LIKE 'zqx-curadora%'";

    internal static readonly string[] Labels = ["texto-bruto/1/v1", "texto-bruto/2/v1", "mapa-reversao/1/v1", "mapa-reversao/2/v1"];

    private readonly MapKeySource key;

    internal ReversalScreensWorld(SubmissionWorld submissions, SessionedHost host, (long Curator, long Second, long Other) people, StillClock clock, MapKeySource key)
    {
        Submissions = submissions;
        Host = host;
        (Curator, Second, Other) = people;
        Clock = clock;
        this.key = key;
    }

    internal SubmissionWorld Submissions { get; }

    internal SessionedHost Host { get; }

    internal StillClock Clock { get; }

    /// <summary>The person of the curation of the first domain who asks.</summary>
    internal long Curator { get; }

    /// <summary>The other person of the curation of the first domain, who decides.</summary>
    internal long Second { get; }

    /// <summary>The person of the curation of the second domain alone.</summary>
    internal long Other { get; }

    internal static long Annotator => SubmissionWorld.Person;

    internal ReversalDesk Desk => Host.Services.GetRequiredService<ReversalDesk>();

    /// <summary>The lines the host logged, of every level.</summary>
    internal RecordedLog Log => Host.Services.GetRequiredService<RecordedLog>();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>The world over a database of its own, with the people, the batch and the grants seeded.</summary>
    /// <param name="refusals">Whether the refusals go to the chain, as the root of the host sends them; off, a test counts only the events of what it does.</param>
    /// <param name="recognizer">The recognizer the free text goes through; none given finds nothing.</param>
    [SuppressMessage("Reliability", "CA2000", Justification = "The world takes the submissions and the host it is given and lets go of them with itself.")]
    internal static async Task<ReversalScreensWorld> StartAsync(bool refusals = false, IRecognizer? recognizer = null)
    {
        var submissions = await SubmissionWorld.CreateAsync(labels: Labels);
        var database = submissions.Database;
        await database.RunAsOwnerAsync(
            [
                "INSERT INTO public.person (name, function_name) VALUES ('zqx-curadora', 'Curadoria do acervo'), ('zqx-curadora-2', 'Curadoria do acervo'), ('zqx-curadora-b', 'Curadoria do acervo')",
                $"INSERT INTO public.derivation_label (label) VALUES {string.Join(", ", Labels.Select(label => $"('{label}')"))}",
                .. SeededBatches.Statements(1),
                "SELECT set_config('app.actor', 'system:copy', true), set_config('app.domain', '1', true)",
                ItemTexts.VersionRow(1),
            ]);
        await database.RunAsOwnerAsync(Grants);
        var ids = await database.FirstColumnAsOwnerAsync("SELECT id::text FROM public.person WHERE name LIKE 'zqx-curadora%' ORDER BY name");
        (long Curator, long Second, long Other) people = (Parsed(ids[0]), Parsed(ids[1]), Parsed(ids[2]));
        var clock = new StillClock();
        var source = submissions.DataSource;
        var key = new MapKeySource();
        var host = await SessionedHost.StartAsync(
            services => services
                .AddSingleton(new ServiceCollection().AddSingleton(source).AddSingleton<IMasterKeySource>(key).BuildServiceProvider())
                .AddSingleton(recognizer ?? AnsweringRecognizer.Finding())
                .AddSingleton<TimeProvider>(clock).AddSingleton<RecordedLog>().AddSingleton<ILoggerProvider>(provider => provider.GetRequiredService<RecordedLog>())
                .AddSingleton(provider => new OperatorAdministration(
                    new PersonRegistry(source), new PersonCredentials(source, new PasswordDerivation(1)), provider.GetRequiredService<SessionStore>(), new PersonNotices(source)))
                .AddSingleton<DomainGrants>(new GrantedTo((SubmissionWorld.Domain, [people.Curator, people.Second, Annotator]), (SubmissionWorld.OtherDomain, [people.Other, people.Curator])))
                .AddSingleton(provider => new GrantDesk(source, provider.GetRequiredService<SessionStore>(), new GrantLimits(MaximumDays: 90, NoticeLeadDays: 15), clock))
                .AddSingleton(new DomainListing(source)).AddSingleton(new TaxonomyVersions(source)).AddSingleton(submissions.Taxonomies)
                .AddSingleton(new Campaigns(source, clock, CampaignDraws.Drawing))
                .AddSingleton(new CampaignAssignments(source, clock, CampaignDraws.Drawing)).AddSingleton(new WorkList(source, TimeSpan.FromDays(7)))
                .AddSingleton(provider => new MarkingDesk(provider.GetRequiredService<TaxonomiesInForce>(), SuggestionMechanism.Exercise, new MarkingForms(clock))).AddSingleton(new OpenedForms(clock))
                .AddSingleton(new ItemListing(source)).AddSingleton(new PersonRegistry(source)).AddSingleton(new PersonalDataReports(source, clock)).AddSingleton(new ItemReports(source, clock)).AddSingleton(new AccessSeries(source))
                .AddSingleton(provider => refusals ? new RefusalRecord(new CustodyChain(source), new RefusalMinute(), provider.GetRequiredService<TimeProvider>()) : null!),
            routes =>
            {
                ScreenGate.Use((IApplicationBuilder)routes);
                BatchRoutes.Map(routes);
                ReportScreensEndpoint.Map(routes);
                MarkingScreensEndpoint.Map(routes);
                CodebookScreensEndpoint.Map(routes);
                CodebookEndpoint.Map(routes);
                EventsScreensEndpoint.Map(routes);
                CampaignScreensEndpoint.Map(routes);
                AssignmentScreensEndpoint.Map(routes);
                GrantScreensEndpoint.Map(routes);
            },
            Token);
        return new ReversalScreensWorld(submissions, host, people, clock, key);
    }

    /// <summary>A pseudonymized item of the domain with one marker of its own, written as the pseudonymization writes it, by the curator of the case.</summary>
    internal Task<(long Item, string Marker)> ItemAsync() => ItemInAsync(SubmissionWorld.Domain);

    /// <summary>Checks every entry of the first domain that waits, as the worker of the host does.</summary>
    internal async Task CheckGlossaryAsync()
    {
        var checking = new GlossaryChecking(Submissions.DataSource, Submissions.Content, CompositionRoot.ExampleCheckOf(Submissions.DataSource, Submissions.Content));
        while (await checking.StepAsync(SubmissionWorld.Domain, Token) is not null)
        {
            // Each step checks one entry; nothing else is left to do with it.
        }
    }

    /// <summary>A pseudonymized item of the domain in a batch of its own still open, which the stock does not show.</summary>
    internal async Task<long> ItemOfAnOpenBatchAsync()
    {
        await Submissions.Database.RunAsOwnerAsync(
            "ALTER TABLE content.ingestion_batch DISABLE TRIGGER batch_open_needs_event",
            $"SELECT set_config('app.actor', 'system:copy', false), set_config('app.domain', '{SubmissionWorld.Domain}', false)",
            $"INSERT INTO content.ingestion_batch (domain_id, state, opened_by, condition) SELECT {SubmissionWorld.Domain}, 'open', min(id), 'restrita' FROM public.person",
            "SELECT set_config('app.domain', '', false)",
            "ALTER TABLE content.ingestion_batch ENABLE ALWAYS TRIGGER batch_open_needs_event");
        // The rows of a batch are seen only in its domain, which the owner declares no longer: the superuser reads past the policy.
        var batch = Parsed(await ScalarAsync("SELECT max(id)::text FROM content.ingestion_batch"));
        return (await ItemInAsync(batch)).Item;
    }

    private async Task<(long Item, string Marker)> ItemInAsync(long batch)
    {
        const int domain = SubmissionWorld.Domain;
        var marker = ItemTexts.Marker();
        var item = ItemTexts.Of("zqx-bruto", "zqx-limpo", $"zqx {marker} zqx") with { Map = [new NewMapEntry(marker, Original, false, OccurrenceDestination.Pseudonymize)] };
        var written = await new ContentWriter(Submissions.DataSource, Submissions.Content).As(ContentActor.Person(Curator)).AddPseudonymizedItemAsync(domain, batch, item, Token);
        return (Assert.NotNull(written.ItemId), marker);
    }

    /// <summary>
    /// A material of the domain in an accepted batch of its own, of the form given: its items written in the order given, each with its pseudonymized text and the structure it
    /// declares, the marker of its author an entry of its map, as the ingestion writes them, and assigned to who annotates in the domain.
    /// </summary>
    internal async Task<IReadOnlyList<long>> MaterialAsync(string form, params (string Text, ItemStructure? Structure)[] items)
    {
        var written = await UnassignedAsync(form, items);
        await SeededAssignments.EveryoneAsync(Submissions.Database, SubmissionWorld.Domain);
        return written;
    }

    /// <summary>A material as the one above, assigned to nobody and with no campaign opened over it.</summary>
    internal async Task<IReadOnlyList<long>> UnassignedAsync(string form, params (string Text, ItemStructure? Structure)[] items)
    {
        await Submissions.Database.RunAsOwnerAsync(SeededBatches.StatementsOfForm(SubmissionWorld.Domain, form));
        var batch = Parsed(await ScalarAsync("SELECT max(id)::text FROM content.ingestion_batch"));
        var writer = new ContentWriter(Submissions.DataSource, Submissions.Content).As(ContentActor.Person(Curator));
        var written = new List<long>();
        foreach (var (text, structure) in items)
        {
            var entry = new NewMapEntry(structure?.AuthorMarker ?? ItemTexts.Marker(), Original, structure?.AuthorMarker is not null, OccurrenceDestination.Pseudonymize);
            var item = ItemTexts.Of("zqx-bruto", "zqx-limpo", text) with { Map = [entry], Structure = structure };
            written.Add(Assert.NotNull((await writer.AddPseudonymizedItemAsync(SubmissionWorld.Domain, batch, item, Token)).ItemId));
        }

        return written;
    }

    internal static Dictionary<string, string> Draft(long item, string marker) => new(StringComparer.Ordinal)
    {
        ["item"] = item.ToString(CultureInfo.InvariantCulture),
        ["marcador"] = marker,
        ["prazo"] = "30",
        ["motivo"] = "zqx-motivo-sintetico",
        ["uso"] = "zqx-uso-sintetico",
    };

    /// <summary>A request sent by the screen by the person given, the first of the curation by default: its identifier, from the address the answer leads to, and its item.</summary>
    internal async Task<(long Id, long Item)> AskedAsync(long? person = null)
    {
        var (item, marker) = await ItemAsync();
        var sent = await PostAsync(ScreenPaths.ReversalAsk, Draft(item, marker), person);
        Assert.Equal(HttpStatusCode.SeeOther, sent.Status);
        var id = (sent.Location ?? throw new InvalidOperationException("The answer leads nowhere."))[(ScreenPaths.ReversalMine.Length + 1)..].Split('?')[0];
        return (Parsed(id), item);
    }

    /// <summary>The day after the one of the clock, as the field of the date takes it.</summary>
    internal string Tomorrow => DayAfter(1);

    /// <summary>The day after the one of the clock, as the screens show it.</summary>
    internal string TomorrowShown => DayAfterShown(1);

    /// <summary>The day so many days after the one of the clock, in universal time, as the field of the date takes it.</summary>
    internal string DayAfter(int days) => DateOnly.FromDateTime(Clock.GetUtcNow().UtcDateTime).AddDays(days).ToString("O", CultureInfo.InvariantCulture);

    /// <summary>The day so many days after the one of the clock, in universal time, as the screens show it.</summary>
    internal string DayAfterShown(int days)
    {
        var day = DateOnly.FromDateTime(Clock.GetUtcNow().UtcDateTime).AddDays(days);
        return string.Create(CultureInfo.InvariantCulture, $"{day.Day:00}/{day.Month:00}/{day.Year}");
    }

    internal async Task<Reply> GetAsync(string route, long? person = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(route, UriKind.Relative));
        return await SendAsync(request, person);
    }

    internal async Task<Reply> PostAsync(string route, IEnumerable<KeyValuePair<string, string>> fields, long? person = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(route, UriKind.Relative)) { Content = new FormUrlEncodedContent(fields) };
        return await SendAsync(request, person);
    }

    /// <summary>
    /// The first value of the query, read as the superuser: the requests and their authorizations are held to the row policy of the domain even for the owner, and a count read so
    /// sees every row of every domain; an empty value reads as empty.
    /// </summary>
    [SuppressMessage("Security", "CA2100", Justification = "The queries are literals of the calling tests, never input.")]
    internal async Task<string> ScalarAsync(string query)
    {
        await using var connection = new NpgsqlConnection(Submissions.Database.SuperuserConnectionString);
        await connection.OpenAsync(Token);
        await using var command = new NpgsqlCommand(query, connection);
        return Convert.ToString(await command.ExecuteScalarAsync(Token), CultureInfo.InvariantCulture) ?? "";
    }

    public async ValueTask DisposeAsync()
    {
        await Host.DisposeAsync();
        await Submissions.DisposeAsync();
    }

    /// <summary>Makes the chain refuse, as broken, every event of the steps given from now on.</summary>
    internal Task RefuseInTheChainAsync(params string[] steps) => RefuseAsync("CE002", steps);

    /// <summary>Makes every event of the step given lose its link to another writer from now on, whatever the attempts.</summary>
    internal Task LoseEveryLinkAsync(string step) => RefuseAsync("40001", step);

    private Task RefuseAsync(string sqlState, params string[] steps) =>
        Submissions.Database.ExecuteAsSuperuserAsync(
            "CREATE FUNCTION public.zqx_chain_refuses() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $f$ "
            + $"BEGIN RAISE EXCEPTION 'refused' USING ERRCODE = '{sqlState}'; END $f$; "
            + $"CREATE TRIGGER zqx_chain_refuses BEFORE INSERT ON public.custody_event FOR EACH ROW WHEN (NEW.step IN ('{string.Join("', '", steps)}')) "
            + "EXECUTE FUNCTION public.zqx_chain_refuses()");

    /// <summary>Changes the first event of the chain and has the verification find it, so that the chain is broken from then on.</summary>
    internal async Task BreakTheChainAsync()
    {
        await ChangeTheChainAsync("UPDATE public.custody_event SET item_id = item_id + 1 WHERE sequence = 1");
        Assert.Equal(1, (await new CustodyVerifier(Submissions.DataSource, TimeProvider.System).VerifyAsync(Token)).FirstInconsistent?.Sequence);
    }

    /// <summary>Changes the chain outside the system, as only the superuser can, with no verification after it.</summary>
    internal Task ChangeTheChainAsync(string change) => Submissions.Database.ExecuteAsSuperuserAsync(
        $"ALTER TABLE public.custody_event DISABLE TRIGGER custody_event_never_changed; {change}; ALTER TABLE public.custody_event ENABLE ALWAYS TRIGGER custody_event_never_changed");

    /// <summary>
    /// Makes every authorization expired a day ago in the database, the only clock of the term, which the world's does not move: the change is set aside for the one statement,
    /// as only the superuser can, so that the screens and a renewal are judged as the day after the term would.
    /// </summary>
    internal Task ExpireInTheDatabaseAsync() =>
        Submissions.Database.ExecuteAsSuperuserAsync(
            "ALTER TABLE content.reversal_authorization DISABLE TRIGGER reversal_authorization_never_changes; "
            + "UPDATE content.reversal_authorization SET authorized_at = now() - interval '2 days', valid_until = now() - interval '1 day'; "
            + "ALTER TABLE content.reversal_authorization ENABLE ALWAYS TRIGGER reversal_authorization_never_changes");

    /// <summary>The day the last authorization held until, as the screens show it, read from the database.</summary>
    internal Task<string> LastTermShownAsync() =>
        ScalarAsync("SELECT to_char(valid_until AT TIME ZONE 'UTC', 'DD/MM/YYYY') FROM content.reversal_authorization ORDER BY id DESC LIMIT 1");

    /// <summary>From now on the gate lets the person given into the first domain, as it does the annotator of the world.</summary>
    internal void LetIn(long person) => ((GrantedTo)Host.Services.GetRequiredService<DomainGrants>()).Add(SubmissionWorld.Domain, person);

    /// <summary>Loads and records the rehearsal taxonomy of the first domain, as the check of a start does, after which it is the one in force.</summary>
    internal async Task LoadTaxonomyAsync()
    {
        var check = await new TaxonomyCheck(
                _ => Task.FromResult<IReadOnlyList<TaxonomyDomain>>([new(SubmissionWorld.Domain, SubmissionWorld.NameOf(SubmissionWorld.Domain))]),
                new RehearsalTaxonomy(RehearsalFolders.First).Folder, CodebookParts.RecorderOf(Submissions.DataSource, key), Host.Services.GetRequiredService<TaxonomiesInForce>())
            .RunAsync(Token);
        Assert.Equal(CheckStatus.Passed, check.Status);
    }

    /// <summary>From now on the key reads as unreadable, as a file damaged after the start would.</summary>
    internal void LoseTheKey() => key.Lost = true;

    /// <summary>Does the act once, the next time the key is read, which on the screen of an item is after the gate and the facts let the person through and before the text is read.</summary>
    internal void BeforeTheNextKey(Func<Task> act) => key.Before(act);

    private static long Parsed(string id) => long.Parse(id, NumberStyles.None, CultureInfo.InvariantCulture);

    private async Task<Reply> SendAsync(HttpRequestMessage request, long? person)
    {
        request.Headers.Accept.ParseAdd(SampleReviewWorld.Browser);
        using var response = await Host.SendAsync(request, Host.Sessions.Open(person ?? Curator), encrypted: true, Token);
        return new Reply(response.StatusCode, response.Headers.Location?.OriginalString, WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(Token)));
    }

    /// <summary>The key of the test, with the labels of the raw text and of the map of both domains, as the installation would load them.</summary>
    internal sealed class MapKeySource : IMasterKeySource
    {
        public string Origin => "zqx-test";

        private Func<Task>? before;

        internal bool Lost { get; set; }

        internal void Before(Func<Task> act) => before = act;

        public async Task<MasterKeyReading> ReadAsync(CancellationToken cancellationToken)
        {
            if (Interlocked.Exchange(ref before, null) is { } act)
            {
                await act();
            }

            if (Lost)
            {
                return MasterKeyReading.Unreadable("zqx-chave-ilegivel");
            }

            var key = Enumerable.Range(0, MasterKey.Length).Select(index => (byte)(0x5A ^ ((index * 29) + 3))).ToArray();
            var secret = Enumerable.Range(0, MasterKey.Length).Select(index => (byte)(0xA7 ^ ((index * 31) + 11))).ToArray();
            return MasterKeyReading.FromBytes(key, DerivationLabels.Of(Labels), CustodyEpochs.Of(new Dictionary<int, byte[]> { [1] = secret }), "zqx-test");
        }
    }

    private sealed class GrantedTo(params (int Domain, List<long> People)[] grants) : DomainGrants
    {
        internal void Add(int domain, long person) => grants.Single(grant => grant.Domain == domain).People.Add(person);

        internal override Task<IEnumerable<string>> GrantedToAsync(long entered, CancellationToken cancellationToken) =>
            Task.FromResult<IEnumerable<string>>([.. grants.Where(grant => grant.People.Contains(entered)).Select(grant => SubmissionWorld.NameOf(grant.Domain))]);
    }
}
