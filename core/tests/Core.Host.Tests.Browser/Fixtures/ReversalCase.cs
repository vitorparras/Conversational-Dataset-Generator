using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Core.Annotation;
using Core.Annotation.Suggesting;
using Core.Boundary.Contracts;
using Core.Host.Campaigning;
using Core.Host.Endpoints;
using Core.Host.Marking;
using Core.Ingestion.Contracts.Reversal;
using Core.Persistence.Content;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Drafting;
using Core.Persistence.Content.Glossary;
using Core.Persistence.Content.Reporting;
using Core.Persistence.Content.Reversal;
using Core.Persistence.Content.Writing;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Domains;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Keys;
using Core.Platform.Startup;
using Core.Tests.Support.Annotation;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Core.Host.Tests.Browser.Fixtures;

/// <summary>
/// The case of the screens of the reversal of a marker (issues 614 and 615) with the real routes and the desk the root registers, over a database with one domain, <see cref="Domain"/>, granted to
/// the person of the curation of the host and to a second one, <see cref="Second"/>, who decides what the first asks. The key is synthetic and holds the labels of the raw text and of the map of
/// the domain; each item is written as the pseudonymization writes it, with one marker of its own. <see cref="HoldTheReveals"/> keeps the post of a revelation on the server.
/// </summary>
internal sealed class ReversalCase : IAsyncDisposable
{
    /// <summary>The domain both people of the curation have granted, which is the active one.</summary>
    public const string Domain = "zqx-dominio-a";

    /// <summary>The original every item stands its marker for, shown only by a revelation.</summary>
    public const string Original = "zqx-original-sintetico";

    private static readonly string[] Labels = ["texto-bruto/1/v1", "mapa-reversao/1/v1"];

    private readonly PostGate gate;

    internal ReversalCase(ScreenHost host, (string Second, string Annotator, string Arbiter) people, long secondId, PostGate gate)
    {
        Host = host;
        (Second, Annotator, Arbiter) = people;
        SecondId = secondId;
        this.gate = gate;
    }

    public ScreenHost Host { get; }

    /// <summary>The other person of the curation of the domain, with the password of the run.</summary>
    public string Second { get; }

    public long SecondId { get; }

    /// <summary>The person of the annotation of the domain, with the password of the run, who reads the items to annotate (issue 126).</summary>
    public string Annotator { get; }

    /// <summary>The person who arbitrates in the domain, with the password of the run.</summary>
    public string Arbiter { get; }

    /// <summary>How many posts of a revelation reached the server.</summary>
    public int Reveals => gate.Posts;

    /// <summary>The case with the screens of the reversal and of the annotation, and the others of the curation, so that its menu is the whole one of the host.</summary>
    [SuppressMessage("Reliability", "CA2000", Justification = "The host goes to the case that is returned, which disposes it.")]
    public static async Task<ReversalCase> StartAsync(CancellationToken cancellationToken)
    {
        var second = $"zqx-curadoria-2-{Guid.NewGuid():N}";
        var annotator = $"zqx-anotacao-{Guid.NewGuid():N}";
        var arbiter = $"zqx-arbitragem-{Guid.NewGuid():N}";
        long secondId = 0;
        var kept = new TaxonomiesInForce();
        var gate = new PostGate(request => request.Path.StartsWithSegments(ScreenPaths.ReversalMine) && request.Path.Value?.EndsWith("/revelar", StringComparison.Ordinal) == true);
        var host = await ScreenHost.StartAsync(
            new ScreenParts
            {
                Services = (services, setup) =>
                    _ = services.AddSingleton<DomainGrants>(provider => new GrantedToTheCuration(provider.GetRequiredService<NpgsqlDataSource>(), [setup.People.Curator, second, annotator, arbiter]))
                        .AddSingleton(provider => new ServiceCollection().AddSingleton(provider.GetRequiredService<NpgsqlDataSource>())
                            .AddSingleton<IMasterKeySource>(new SyntheticKey()).BuildServiceProvider())
                        .AddSingleton(provider => new DomainListing(provider.GetRequiredService<NpgsqlDataSource>()))
                        .AddSingleton(provider => new TaxonomyVersions(provider.GetRequiredService<NpgsqlDataSource>()))
                        .AddSingleton<IRecognizer>(new NamedPersonRecognizer())
                        .AddSingleton(kept)
                        .AddSingleton(new MarkingDesk(kept, SuggestionMechanism.Exercise, new MarkingForms(TimeProvider.System)))
                        .AddSingleton(new OpenedForms(TimeProvider.System))
                        .AddSingleton(TimeProvider.System)
                        .AddSingleton(DivergenceDesk.Of)
                        .AddSingleton(provider => new Annotations(provider.GetRequiredService<NpgsqlDataSource>(), TimeProvider.System, SeededAnnotations.Alike))
                        .AddSingleton(provider => new WorkList(provider.GetRequiredService<NpgsqlDataSource>(), TimeSpan.FromDays(7)))
                        .AddSingleton(provider => new Campaigns(
                            provider.GetRequiredService<NpgsqlDataSource>(), TimeProvider.System, CampaignDraws.Drawing))
                        .AddSingleton(provider => new CampaignAssignments(
                            provider.GetRequiredService<NpgsqlDataSource>(), TimeProvider.System, CampaignDraws.Drawing))
                        .AddSingleton(provider => new PersonalDataReports(provider.GetRequiredService<NpgsqlDataSource>(), TimeProvider.System))
                        .AddSingleton(provider => new ItemReports(provider.GetRequiredService<NpgsqlDataSource>(), TimeProvider.System))
                        .AddSingleton(provider => new AnnotationDrafts(provider.GetRequiredService<NpgsqlDataSource>(), TimeSpan.FromDays(7))),
                Screens = routes =>
                {
                    BatchRoutes.Map(routes);
                    MarkingScreensEndpoint.Map(routes);
                    MarkingDraftEndpoint.Map(routes);
                    WorkListScreensEndpoint.Map(routes);
                    DivergenceScreensEndpoint.Map(routes);
                    CodebookScreensEndpoint.Map(routes);
                    CampaignScreensEndpoint.Map(routes);
                    AssignmentScreensEndpoint.Map(routes);
                    ReportScreensEndpoint.Map(routes);
                    GrantScreensEndpoint.Map(routes);
                    DomainScreensEndpoint.Map(routes);
                    EmptyingScreensEndpoint.Map(routes);
                },
                Pipeline = (started, parts) =>
                {
                    _ = started.Use(gate.ServeAsync);
                    ScreenHost.StandardPipeline(started, parts);
                },
                Disposing = gate.Release,
                Prepare = SeedAsync,
                Finish = async started =>
                {
                    secondId = await started.AddPersonAsync(second, PersonFunctions.Curation, cancellationToken);
                    await SeededGrants.GrantAsync(started.Database, started.CuratorId, Domain, PersonFunctions.Curation);
                    await SeededGrants.GrantAsync(started.Database, secondId, Domain, PersonFunctions.Curation);
                    var annotatorId = await started.AddPersonAsync(annotator, PersonFunctions.Annotation, cancellationToken);
                    await SeededGrants.GrantAsync(started.Database, annotatorId, Domain, PersonFunctions.Annotation);
                    var arbiterId = await started.AddPersonAsync(arbiter, PersonFunctions.Arbitration, cancellationToken);
                    await SeededGrants.GrantAsync(started.Database, arbiterId, Domain, PersonFunctions.Arbitration);
                    await LoadTaxonomyAsync(started, kept, cancellationToken);
                },
            },
            cancellationToken);
        return new ReversalCase(host, (second, annotator, arbiter), secondId, gate);
    }

    /// <summary>A pseudonymized item of the domain with one marker of its own: its identifier and the marker.</summary>
    public async Task<(long Item, string Marker)> ItemAsync()
    {
        var marker = ItemTexts.Marker();
        var item = ItemTexts.Of("zqx-bruto", "zqx-limpo", $"zqx {marker} zqx") with { Map = [new NewMapEntry(marker, Original, false, OccurrenceDestination.Pseudonymize)] };
        using var reading = await new SyntheticKey().ReadAsync(CancellationToken.None);
        await using var source = NpgsqlDataSource.Create(Host.Database.AppConnectionString);
        var writer = new ContentWriter(source, CompositionRoot.ContentOf(reading, new HashSet<string>(Labels, StringComparer.Ordinal))).As(ContentActor.Of(SystemWork.GuaranteeCheck));
        var written = await writer.AddPseudonymizedItemAsync(1, 1, item, CancellationToken.None);
        return (written.ItemId ?? throw new InvalidOperationException("The item was not written."), marker);
    }

    /// <summary>Leaves the last entry of the glossary with the check part of the way, as a step of it over a large material does.</summary>
    /// <param name="looked">How many items it looked in.</param>
    /// <param name="total">How many there are.</param>
    public Task LeaveCheckHalfwayAsync(int looked, int total) => Host.Database.RunAsOwnerAsync(
        "SELECT set_config('app.actor', 'system:glossary_check', false), set_config('app.domain', '1', false)",
        string.Create(CultureInfo.InvariantCulture, $"UPDATE content.glossary_entry SET checked_items = {looked}, items_to_check = {total} WHERE id = (SELECT max(id) FROM content.glossary_entry)"),
        "SELECT set_config('app.domain', '', false)");

    /// <summary>Checks every entry of the glossary that waits, as the worker of the host does.</summary>
    public async Task CheckGlossaryAsync()
    {
        using var reading = await new SyntheticKey().ReadAsync(CancellationToken.None);
        await using var source = NpgsqlDataSource.Create(Host.Database.AppConnectionString);
        var content = CompositionRoot.ContentOf(reading, new HashSet<string>(Labels, StringComparer.Ordinal));
        var checking = new GlossaryChecking(source, content, CompositionRoot.ExampleCheckOf(source, content));
        while (await checking.StepAsync(1, CancellationToken.None) is not null)
        {
            // Each step checks one entry; nothing else is left to do with it.
        }
    }

    /// <summary>
    /// A conversation of the domain in an accepted batch of its own, its messages one minute apart in the order given and all by one author, whose marker its map holds: the identifiers
    /// of the messages in their order.
    /// </summary>
    public async Task<IReadOnlyList<long>> ConversationAsync(params string[] messages)
    {
        await Host.Database.RunAsOwnerAsync(
            "ALTER TABLE content.ingestion_batch DISABLE TRIGGER batch_is_born_open",
            "ALTER TABLE content.ingestion_batch DISABLE TRIGGER batch_open_needs_event",
            "SELECT set_config('app.actor', 'system:copy', false), set_config('app.domain', '1', false)",
            "INSERT INTO content.ingestion_batch (domain_id, state, opened_by, condition, closed_at, declared_form) SELECT 1, 'accepted', min(id), 'restrita', now(), 'conversation' FROM public.person",
            "SELECT set_config('app.domain', '', false)",
            "ALTER TABLE content.ingestion_batch ENABLE ALWAYS TRIGGER batch_is_born_open",
            "ALTER TABLE content.ingestion_batch ENABLE ALWAYS TRIGGER batch_open_needs_event");
        await using var superuser = NpgsqlDataSource.Create(Host.Database.SuperuserConnectionString);
        await using var newest = superuser.CreateCommand("SELECT max(id) FROM content.ingestion_batch");
        var batch = (long)(await newest.ExecuteScalarAsync(CancellationToken.None))!;
        using var reading = await new SyntheticKey().ReadAsync(CancellationToken.None);
        await using var source = NpgsqlDataSource.Create(Host.Database.AppConnectionString);
        var writer = new ContentWriter(source, CompositionRoot.ContentOf(reading, new HashSet<string>(Labels, StringComparer.Ordinal))).As(ContentActor.Of(SystemWork.GuaranteeCheck));
        var author = ItemTexts.Marker();
        var said = new DateTimeOffset(2031, 3, 4, 8, 0, 0, TimeSpan.Zero);
        var written = new List<long>();
        foreach (var (text, position) in messages.Select((text, position) => (text, position)))
        {
            var item = ItemTexts.Of("zqx-bruto", "zqx-limpo", text) with
            {
                Map = [new NewMapEntry(author, Original, true, OccurrenceDestination.Pseudonymize)],
                Structure = new ItemStructure(position, SaidAt: said.AddMinutes(position), AuthorMarker: author),
            };
            var added = await writer.AddPseudonymizedItemAsync(1, batch, item, CancellationToken.None);
            written.Add(added.ItemId ?? throw new InvalidOperationException("The message was not written."));
        }

        await SeededAssignments.EveryoneAsync(Host.Database, 1);
        return written;
    }

    /// <summary>
    /// An item two new people of the annotation read into different categories, each with a word of its own as the support, and the divergence their readings opened, by the rule the
    /// application composes.
    /// </summary>
    public async Task<(long Item, long Divergence)> DivergedAsync()
    {
        var token = TestContext.Current.CancellationToken;
        var readers = new List<long>();
        for (var reader = 0; reader < 2; reader++)
        {
            readers.Add(await Host.AddPersonAsync($"zqx-leitura-{Guid.NewGuid():N}", PersonFunctions.Annotation, token));
            await SeededGrants.GrantAsync(Host.Database, readers[reader], Domain, PersonFunctions.Annotation);
        }

        var item = (await ConversationAsync("zqx-um zqx-dois"))[0];
        await using var source = NpgsqlDataSource.Create(Host.Database.AppConnectionString);
        var annotations = new Annotations(source, TimeProvider.System, DivergenceReading.Compare);
        foreach (var (person, category, start, end) in new[] { (readers[0], "zqx-cat-a", 0, 6), (readers[1], "zqx-cat-b", 7, 15) })
        {
            var clearance = Assert.NotNull(await annotations.ClearanceOfAsync(person, 1, item, token));
            var row = SeededAnnotations.Row(1, person, item, category) with { Support = AnnotationSupport.LinesOf([new AnnotationSupport(item, 1, start, end, clearance)]) };
            var recorded = await annotations.RecordAsync(await SeededAnnotations.InOpenCampaignAsync(source, row), token);
            Assert.Equal(AnnotationOutcome.Recorded, recorded.Outcome);
        }

        await using var superuser = NpgsqlDataSource.Create(Host.Database.SuperuserConnectionString);
        await using var opened = superuser.CreateCommand("SELECT id FROM content.divergence WHERE item_id = @item");
        _ = opened.Parameters.AddWithValue("item", item);
        return (item, (long)(await opened.ExecuteScalarAsync(token))!);
    }

    /// <summary>A request of the person of the curation of the host over a new item, asked as the screen asks it, for the second person to decide.</summary>
    public async Task<(long Request, long Item, string Marker)> AskedAsync(string reason = "zqx-motivo-sintetico", string use = "zqx-uso-sintetico")
    {
        var (item, marker) = await ItemAsync();
        using var access = await Host.Services.GetRequiredService<ReversalDesk>().OpenAsync(CancellationToken.None) ?? throw new InvalidOperationException("The key was not read.");
        var draft = new ReversalRequestDraft { Item = item.ToString(CultureInfo.InvariantCulture), Marker = marker, Term = "30", Reason = reason, Use = use };
        var asked = await access.Requests.AskAsync(1, Host.CuratorId, draft, CancellationToken.None);
        return (asked.Id ?? throw new InvalidOperationException($"The request ended in {asked.Outcome}."), item, marker);
    }

    /// <summary>A request of the person of the curation of the host, authorized by the second person until tomorrow: its identifier, its item and its marker.</summary>
    public async Task<(long Request, long Item, string Marker)> AuthorizedAsync()
    {
        var asked = await AskedAsync();
        using var access = await Host.Services.GetRequiredService<ReversalDesk>().OpenAsync(CancellationToken.None) ?? throw new InvalidOperationException("The key was not read.");
        var decided = await access.Requests.AuthorizeAsync(new ReversalAct(1, asked.Request, SecondId), DateTimeOffset.UtcNow.AddDays(1), CancellationToken.None);
        return decided.Outcome == ReversalOutcome.Recorded ? asked : throw new InvalidOperationException($"The authorization ended in {decided.Outcome}.");
    }

    /// <summary>From now on every post of a revelation waits on the server until the test calls <see cref="Release"/>.</summary>
    public void HoldTheReveals() => gate.Hold();

    public void Release() => gate.Release();

    /// <summary>Waits for the server to have counted the posts of a revelation expected.</summary>
    public Task WaitForRevealsAsync(int expected) => gate.WaitForAsync(expected, TestContext.Current.CancellationToken);

    public ValueTask DisposeAsync() => Host.DisposeAsync();

    /// <summary>The first synthetic taxonomy, loaded and recorded by the check of the start for the domain of the case, which the file does not name.</summary>
    private static async Task LoadTaxonomyAsync(ScreenHost host, TaxonomiesInForce kept, CancellationToken cancellationToken)
    {
        var check = await new TaxonomyCheck(
                _ => Task.FromResult<IReadOnlyList<TaxonomyDomain>>([new(1, TaxonomyCase.Granted)]), TaxonomyFiles.Folder,
                CodebookParts.RecorderOf(host.Services.GetRequiredService<NpgsqlDataSource>(), new SyntheticKey()), kept)
            .RunAsync(cancellationToken);
        if (check.Status != CheckStatus.Passed)
        {
            throw new InvalidOperationException("The taxonomy of the case was not loaded.");
        }
    }

    /// <summary>The domain, the labels the key holds, an accepted batch, the version of the steps and the rehearsal of the recovery.</summary>
    private static async Task SeedAsync(ScratchDatabase database)
    {
        await database.RunAsOwnerAsync(
            [
                $"INSERT INTO public.domain (name) VALUES ('{Domain}')",
                $"INSERT INTO public.derivation_label (label) VALUES {string.Join(", ", Labels.Select(label => $"('{label}')"))}",
                .. SeededBatches.Statements(1),
                "SELECT set_config('app.actor', 'system:copy', true), set_config('app.domain', '1', true)",
                ItemTexts.VersionRow(1),
            ]);
        await using var source = NpgsqlDataSource.Create(database.AppConnectionString);
        var rehearsed = await new CustodyChain(source).AppendAsync(CustodyEvent.RecoveryRehearsed(1, new string('0', 64)), CancellationToken.None);
        if (rehearsed.Outcome != CustodyOutcome.Appended)
        {
            throw new InvalidOperationException($"The rehearsal of the recovery was not appended: {rehearsed.Outcome}.");
        }
    }

    /// <summary>The key of the tests, read anew each time, as the root reads the master key for each act of the reversal.</summary>
    internal sealed class SyntheticKey : IMasterKeySource
    {
        public string Origin => "synthetic";

        public Task<MasterKeyReading> ReadAsync(CancellationToken cancellationToken)
        {
            var key = Enumerable.Range(0, MasterKey.Length).Select(index => (byte)(0x5A ^ ((index * 29) + 3))).ToArray();
            var secret = Enumerable.Range(0, MasterKey.Length).Select(index => (byte)(0xA7 ^ ((index * 31) + 11))).ToArray();
            return Task.FromResult(MasterKeyReading.FromBytes(key, DerivationLabels.Of(Labels), CustodyEpochs.Of(new Dictionary<int, byte[]> { [1] = secret }), "synthetic"));
        }
    }

    /// <summary>The source of grants of the test: the domain to the people of the curation named and none to anyone else.</summary>
    private sealed class GrantedToTheCuration(NpgsqlDataSource source, IReadOnlyCollection<string> curation) : DomainGrants
    {
        internal override async Task<IEnumerable<string>> GrantedToAsync(long entered, CancellationToken cancellationToken)
        {
            await using var command = source.CreateCommand("SELECT name FROM public.person WHERE id = @id");
            _ = command.Parameters.AddWithValue("id", entered);
            return curation.Contains((string?)await command.ExecuteScalarAsync(cancellationToken) ?? string.Empty) ? Enumerable.Repeat(Domain, 1) : None;
        }
    }
}
