using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Core.Annotation;
using Core.Annotation.Suggesting;
using Core.Host.Campaigning;
using Core.Host.Endpoints;
using Core.Host.Marking;
using Core.Host.Operators;
using Core.Host.Screens;
using Core.Host.Tests.Submissions;
using Core.Persistence.Content;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Drafting;
using Core.Persistence.Content.Reporting;
using Core.Persistence.Content.Writing;
using Core.Persistence.Domains;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Keys;
using Core.Platform.Sessions;
using Core.Platform.Startup;
using Core.Tests.Support.Annotation;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

namespace Core.Host.Tests.Annotation;

/// <summary>
/// The two domains of the submissions with an item each, assigned to who annotates there, the taxonomy of the first loaded and recorded by the check of the start from the folder of the rehearsal given, and the person of the
/// annotation granted only the first, behind the real gate with the routes of the form and of the recording. The mechanism of suggestion and the loads of the form are read on
/// each request, so a test changes the mechanism or loses the loads as a restart would.
/// </summary>
internal sealed class MarkingWorld : IAsyncDisposable
{
    private static readonly TimeSpan DraftLifetime = TimeSpan.FromDays(7);

    /// <summary>The same in every world until a restart, so that the pages of two of them compare byte by byte, the name of the cookie included.</summary>
    private static readonly byte[] CookieSecret = RandomNumberGenerator.GetBytes(32);

    private readonly SubmissionWorld submissions;

    private SessionedHost? host;

    private string session = string.Empty;

    private readonly TaxonomiesInForce kept;

    private MarkingWorld(SubmissionWorld submissions, (long Own, long Other) items)
    {
        this.submissions = submissions;
        kept = submissions.Taxonomies;
        (Item, OtherItem) = items;
        Forms = new MarkingForms(Clock);
        Opened = new OpenedForms(Clock) { Secret = CookieSecret };
    }

    /// <summary>The rehearsal taxonomy the last start loaded.</summary>
    internal RehearsalTaxonomy Taxonomy { get; private set; } = null!;

    /// <summary>The categories of the domain that is not the one of the session, which the start loaded when the world was asked for the neighbour.</summary>
    internal IEnumerable<string> CategoriesOfTheNeighbour => kept.Of(SubmissionWorld.OtherDomain)!.Taxonomy.Categories.Select(category => category.Id);

    internal long Item { get; }

    internal long OtherItem { get; }

    /// <summary>The clock the loads of the form are kept by.</summary>
    internal FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero));

    /// <summary>The mechanism of suggestion in force from the next request on.</summary>
    internal SuggestionMechanism Mechanism { get; set; } = SuggestionMechanism.None;

    /// <summary>The source of the master key the texts are opened with.</summary>
    internal ReversalScreensWorld.MapKeySource Key { get; } = new();

    /// <summary>The loads of the form the host keeps.</summary>
    internal MarkingForms Forms { get; private set; }

    /// <summary>The forms the screen opened, which the host keeps as it keeps the loads.</summary>
    internal OpenedForms Opened { get; private set; }

    /// <summary>What the host wrote to its log, to judge that nothing of a text goes to it.</summary>
    internal RecordedLog Log => Host.Services.GetRequiredService<RecordedLog>();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private SessionedHost Host => host ?? throw new InvalidOperationException("The world serves only once its host started.");

    [SuppressMessage("Reliability", "CA2000", Justification = "The world takes the submissions and the host it is given and lets go of them with itself.")]
    internal static async Task<MarkingWorld> CreateAsync(string rehearsal = RehearsalFolders.First, bool withTheNeighbour = false)
    {
        var submissions = await SubmissionWorld.CreateAsync(labels: ReversalScreensWorld.Labels);
        var database = submissions.Database;
        var source = submissions.DataSource;
        await database.RunAsOwnerAsync(
            [
                .. SeededBatches.Statements(SubmissionWorld.Domain, SubmissionWorld.OtherDomain),
                $"INSERT INTO public.derivation_label (label) VALUES {string.Join(", ", ReversalScreensWorld.Labels.Select(label => $"('{label}')"))}",
                $"SELECT set_config('app.actor', 'system:copy', true), set_config('app.domain', '{SubmissionWorld.Domain}', true)",
                ItemTexts.VersionRow(SubmissionWorld.Domain),
            ]);
        var writer = new ContentWriter(source, submissions.Content).As(ContentActor.Person(SubmissionWorld.Person));
        var items = new List<long>();
        foreach (var domain in new[] { SubmissionWorld.Domain, SubmissionWorld.OtherDomain })
        {
            // Without a sanitized text the item is withheld, and the start refuses the taxonomy of a domain whose material it cannot look in.
            var written = await writer.AddPseudonymizedItemAsync(domain, domain, ItemTexts.PseudonymizedItem("zqx-bruto", "zqx-limpo", "zqx-pseudonimizado"), Token);
            items.Add(Assert.NotNull(written.ItemId));
        }

        if (!withTheNeighbour)
        {
            await SeededAssignments.EveryoneAsync(database, SubmissionWorld.OtherDomain);
        }

        await SeededGrants.RevokeAsync(database, SubmissionWorld.Person, SubmissionWorld.NameOf(SubmissionWorld.OtherDomain));
        var world = new MarkingWorld(submissions, (items[0], items[1]));
        await world.BringIntoForceAsync(rehearsal, withTheNeighbour ? [SubmissionWorld.Domain, SubmissionWorld.OtherDomain] : [SubmissionWorld.Domain]);
        await SeededAssignments.EveryoneAsync(database, SubmissionWorld.Domain);
        world.host = await SessionedHost.StartAsync(
            services => services
                .AddSingleton(provider => new OperatorAdministration(
                    new PersonRegistry(source), new PersonCredentials(source, new PasswordDerivation(1)), provider.GetRequiredService<SessionStore>(), new PersonNotices(source)))
                .AddSingleton(new DomainListing(source)).AddSingleton<DomainGrants>(new RegisteredDomainGrants(source))
                .AddSingleton(new AnnotationDrafts(source, DraftLifetime))
                .AddSingleton(new Annotations(source, TimeProvider.System, SeededAnnotations.Alike)).AddSingleton(new WorkList(source, DraftLifetime))
                .AddSingleton(new Campaigns(source, TimeProvider.System, CampaignDraws.Drawing))
                .AddSingleton(new PersonalDataReports(source, TimeProvider.System)).AddSingleton(new ItemReports(source, TimeProvider.System))
                .AddSingleton(new ServiceCollection().AddSingleton(source).AddSingleton<IMasterKeySource>(world.Key).BuildServiceProvider()).AddSingleton(TimeProvider.System).AddSingleton(CompositionRoot.ReadingDeskOf)
                .AddSingleton(world.kept).AddSingleton(DivergenceDesk.Of)
                .AddTransient(_ => new MarkingDesk(world.kept, world.Mechanism, world.Forms)).AddTransient(_ => world.Opened)
                .AddSingleton<RecordedLog>().AddSingleton<ILoggerProvider>(provider => provider.GetRequiredService<RecordedLog>()),
            routes =>
            {
                ScreenGate.Use((IApplicationBuilder)routes);
                MarkingFormEndpoint.Map(routes);
                MarkingEndpoint.Map(routes);
                MarkingScreensEndpoint.Map(routes);
                MarkingDraftEndpoint.Map(routes);
                WorkListScreensEndpoint.Map(routes);
                DivergenceScreensEndpoint.Map(routes);
            },
            Token);
        world.session = world.host.Sessions.Open(SubmissionWorld.Person);
        return world;
    }

    /// <summary>Loads and records the rehearsal taxonomy of the folder given, as the check of a start does, after which it is the one in force.</summary>
    internal Task BringIntoForceAsync(string rehearsal) => BringIntoForceAsync(rehearsal, [SubmissionWorld.Domain]);

    /// <summary>The check of the start over the folder given, which loads, compares and records the taxonomy of the domain of the session; the campaign open is closed first, since it holds the version.</summary>
    internal Task<CheckResult> StartAsync(string folder) => StartAsync(folder, [SubmissionWorld.Domain]);

    private async Task BringIntoForceAsync(string rehearsal, int[] domains)
    {
        Taxonomy = new RehearsalTaxonomy(rehearsal);
        var started = await StartAsync(Taxonomy.Folder, domains);
        Assert.True(started.Status == CheckStatus.Passed, started.Message);
        foreach (var domain in domains)
        {
            await SeededCampaigns.CoverAsync(submissions.Database.AppConnectionString, domain);
        }
    }

    private async Task<CheckResult> StartAsync(string folder, int[] domains)
    {
        foreach (var domain in domains)
        {
            await SeededCampaigns.CloseAsync(submissions.Database.AppConnectionString, domain);
        }

        return await new TaxonomyCheck(
                _ => Task.FromResult<IReadOnlyList<TaxonomyDomain>>([.. domains.Select(domain => new TaxonomyDomain(domain, SubmissionWorld.NameOf(domain)))]), folder,
                CodebookParts.RecorderOf(submissions.DataSource, Key), kept)
            .RunAsync(Token);
    }

    /// <summary>Takes the digests of the categories from the versions recorded, as one recorded before they were kept; only the owner can, without the trigger that keeps a version.</summary>
    internal Task ForgetTheDigestsAsync() => submissions.Database.RunAsOwnerAsync(
        $"SELECT set_config('app.actor', 'system:copy', true), set_config('app.domain', '{SubmissionWorld.Domain}', true)",
        "ALTER TABLE content.taxonomy_version DISABLE TRIGGER taxonomy_version_is_written_once",
        "UPDATE content.taxonomy_version SET category_digests = NULL",
        "ALTER TABLE content.taxonomy_version ENABLE ALWAYS TRIGGER taxonomy_version_is_written_once");

    /// <summary>Opens the session of the person again, since a grant revoked closes the one opened before it.</summary>
    internal void EnterAgain() => session = Host.Sessions.Open(SubmissionWorld.Person);

    /// <summary>Loses every load and every opening of the form, as a restart of the host does.</summary>
    internal void Restart() => (Forms, Opened) = (new MarkingForms(Clock), new OpenedForms(Clock));

    /// <summary>A material of the form given in an accepted batch of its own in the domain of the session, of one item with the pseudonymized text given, assigned to who annotates there.</summary>
    internal async Task<(long Batch, long Item)> MaterialAsync(string form, string text)
    {
        var (batch, items) = await MaterialAsync(form, [text]);
        return (batch, items[0]);
    }

    /// <summary>A material as the one above, of as many items as asked.</summary>
    internal Task<(long Batch, IReadOnlyList<long> Items)> MaterialAsync(string form, int parts) =>
        MaterialAsync(form, [.. Enumerable.Range(1, parts).Select(part => string.Create(CultureInfo.InvariantCulture, $"zqx-parte-{part}"))]);

    /// <summary>A material as the one above, of an item for each of the texts given.</summary>
    internal async Task<(long Batch, IReadOnlyList<long> Items)> MaterialAsync(string form, IReadOnlyList<string> texts)
    {
        await submissions.Database.RunAsOwnerAsync(SeededBatches.StatementsOfForm(SubmissionWorld.Domain, form));
        var batch = long.Parse(Assert.Single(await ReadAsync("SELECT max(id)::text FROM content.ingestion_batch")), CultureInfo.InvariantCulture);
        var writer = new ContentWriter(submissions.DataSource, submissions.Content).As(ContentActor.Person(SubmissionWorld.Person));
        var items = new List<long>();
        foreach (var text in texts)
        {
            var written = await writer.AddPseudonymizedItemAsync(SubmissionWorld.Domain, batch, ItemTexts.PseudonymizedItem("zqx-bruto", "zqx-limpo", text), Token);
            items.Add(Assert.NotNull(written.ItemId));
        }

        await SeededAssignments.EveryoneAsync(submissions.Database, SubmissionWorld.Domain);
        return (batch, items);
    }

    /// <summary>Looks for the examples of the taxonomy in force in a text that came in, and withholds the ones found, as the submission does.</summary>
    internal Task WithholdAsync(string text) =>
        CodebookParts.WithholdingOf(submissions.DataSource, submissions.Content, kept)(SubmissionWorld.Domain, [text], Token);

    /// <summary>Another item of the person, on its own, for an annotation that is not of <see cref="Item"/>.</summary>
    internal async Task<long> AnotherItemAsync() => (await MaterialAsync("comment", "zqx-texto")).Item;

    /// <summary>Opens the form of the item given as the person of the session: the status, and the body read as JSON, a problem included.</summary>
    internal Task<(HttpStatusCode Status, JsonElement Body)> OpenAsync(long item) => OpenAtAsync(item.ToString(CultureInfo.InvariantCulture));

    /// <summary>Opens the form of the conversation given.</summary>
    internal Task<(HttpStatusCode Status, JsonElement Body)> OpenConversationAsync(long conversation) =>
        OpenAtAsync("conversation/" + conversation.ToString(CultureInfo.InvariantCulture));

    private async Task<(HttpStatusCode Status, JsonElement Body)> OpenAtAsync(string target)
    {
        using var response = await Host.GetAsync("/annotations/form/" + target, session, encrypted: true, Token);
        return (response.StatusCode, await BodyAsync(response));
    }

    /// <summary>Opens the form of the item given and posts the annotation with its load, when the form gave one, and with the members of the object given after it.</summary>
    internal async Task<(HttpStatusCode Status, JsonElement Body)> PostAsync(long item, string label)
    {
        var (status, form) = await OpenAsync(item);
        return await PostWithAsync(item, label, status == HttpStatusCode.OK ? form.GetProperty("load").GetString() : null);
    }

    /// <summary>Posts the annotation of the item given with the load given, none to send none, and with the members of the object given after it.</summary>
    internal Task<(HttpStatusCode Status, JsonElement Body)> PostWithAsync(long item, string label, string? load) =>
        PostTargetAsync("\"item\":" + item.ToString(CultureInfo.InvariantCulture), label, load);

    /// <summary>Posts the annotation of the target given, written as the members of the request that name it, with the load given and the members of the object given after it, as the person of the session unless another is given.</summary>
    internal async Task<(HttpStatusCode Status, JsonElement Body)> PostTargetAsync(string target, string label, string? load, long? person = null)
    {
        var json = "{" + target + "," + (load is null ? string.Empty : "\"load\":\"" + load + "\",") + label[1..];
        using var response = await Host.PostAsync(MarkingEndpoint.Route, json, person is { } other ? Host.Sessions.Open(other) : session, Token);
        return (response.StatusCode, await BodyAsync(response));
    }

    /// <summary>The submissions the world is built on, whose chain a test holds.</summary>
    internal SubmissionWorld Submissions => submissions;

    /// <summary>The screen of the item given as the browser asks it, as the person of the session unless another is given, with the mark of its query; with fields, the form posted, a field as often as it comes, until the browser leaves.</summary>
    internal Task<Reply> ScreenAsync(long item, IEnumerable<KeyValuePair<string, string>>? fields = null, long? person = null, string mark = "", CancellationToken leaving = default) =>
        AnsweredAsync($"{ScreenPaths.MarkingItemOf(item)}?{mark}", fields, person, leaving: leaving);

    /// <summary>The list of the person of the session, at its own address or at the one given, which leads to it.</summary>
    internal Task<Reply> ListAsync(string address = ScreenPaths.WorkList) => PageAsync(address);

    /// <summary>The page of the address given as the browser asks it, as the person of the session; with fields, the form posted.</summary>
    internal Task<Reply> PageAsync(string address, IEnumerable<KeyValuePair<string, string>>? fields = null) => AnsweredAsync(address, fields, leaving: Token);

    /// <summary>The glossary beside the form of the item given as the browser asks it, as the person of the session unless another is given; with fields, the form posted.</summary>
    internal Task<Reply> GlossaryScreenAsync(long item, IEnumerable<KeyValuePair<string, string>>? fields = null, long? person = null) =>
        AnsweredAsync(ScreenPaths.MarkingGlossaryOf(item), fields, person, leaving: Token);

    /// <summary>The screen of the item given, loaded again by a browser that holds the cookie given, as the person of the session unless another is given.</summary>
    internal Task<Reply> ReloadAsync(long item, string cookie, long? person = null) => AnsweredAsync(ScreenPaths.MarkingItemOf(item), fields: null, person, cookie, Token);

    /// <summary>What the address given answers the browser, as the person of the session unless another is given; with fields, the form posted.</summary>
    internal async Task<Reply> AnsweredAsync(
        string address, IEnumerable<KeyValuePair<string, string>>? fields = null, long? person = null, string? cookie = null, CancellationToken leaving = default)
    {
        using var request = new HttpRequestMessage(fields is null ? HttpMethod.Get : HttpMethod.Post, new Uri(address, UriKind.Relative));
        request.Headers.Accept.ParseAdd(SampleReviewWorld.Browser);
        if (cookie is not null)
        {
            request.Headers.Add("Cookie", cookie);
        }

        request.Content = fields is null ? null : new FormUrlEncodedContent(fields);
        using var response = await Host.SendAsync(request, person is { } other ? Host.Sessions.Open(other) : session, encrypted: true, leaving == default ? Token : leaving);
        return new Reply(response.StatusCode, response.Headers.Location?.OriginalString, WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(Token)));
    }

    /// <summary>The decisions of criterion consulted beside the form of the item given, as the person of the session, with the query of the address.</summary>
    internal async Task<string> CriteriaAsync(long item, string query)
    {
        using var response = await Host.GetAsync($"{ScreenPaths.MarkingCriteriaOf(item)}?{query}", session, encrypted: true, Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(Token));
    }

    /// <summary>The glossary consulted beside the form of the item given, as the person of the session, with the query of the address; with a term, the search posted with the opening of the form.</summary>
    internal async Task<string> GlossaryAsync(long item, string query, (string Term, string Opening)? searched = null)
    {
        using var request = new HttpRequestMessage(searched is null ? HttpMethod.Get : HttpMethod.Post, new Uri($"{ScreenPaths.MarkingGlossaryOf(item)}?{query}", UriKind.Relative));
        request.Headers.Accept.ParseAdd(SampleReviewWorld.Browser);
        request.Content = searched is { } search ? new FormUrlEncodedContent([new(GlossaryList.TermKey, search.Term), new(MaterialText.OpeningKey, search.Opening)]) : null;
        using var response = await Host.SendAsync(request, session, encrypted: true, Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(Token));
    }

    /// <summary>Sends the fields of the form as the draft of the item given, as the page does in the background, as the person of the session unless another is given.</summary>
    internal async Task<HttpStatusCode> KeepDraftAsync(long item, IEnumerable<KeyValuePair<string, string>> fields, long? person = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, new Uri(ScreenPaths.MarkingDraftOf(item), UriKind.Relative)) { Content = new FormUrlEncodedContent(fields) };
        using var response = await Host.SendAsync(request, person is { } other ? Host.Sessions.Open(other) : session, encrypted: true, Token);
        Assert.Empty(response.StatusCode == HttpStatusCode.NoContent ? await response.Content.ReadAsStringAsync(Token) : string.Empty);
        return response.StatusCode;
    }

    /// <summary>The value the statement reads of the drafts past the policy of their table, which hides them from the owner too.</summary>
    [SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The statements are constants of the tests, never input.")]
    internal async Task<string?> ReadDraftsAsync(string statement)
    {
        await using var connection = await Sql.OpenAsync(submissions.Database.SuperuserConnectionString);
        await using var command = new NpgsqlCommand(statement, connection);
        return (string?)await command.ExecuteScalarAsync(Token);
    }

    /// <summary>Another person of the function given in the domain of the session, who has every item of it when the function is the one of annotating.</summary>
    internal async Task<long> SecondPersonAsync(string function = "Anotação")
    {
        await submissions.Database.RunAsOwnerAsync($"INSERT INTO public.person (name, function_name) SELECT 'zqx-active-' || (max(id) + 1), '{function}' FROM public.person");
        var person = long.Parse(Assert.Single(await ReadAsync("SELECT max(id)::text FROM public.person")), CultureInfo.InvariantCulture);
        await SeededGrants.GrantAsync(submissions.Database, person, SubmissionWorld.NameOf(SubmissionWorld.Domain), function);
        await SeededAssignments.EveryoneAsync(submissions.Database, SubmissionWorld.Domain);
        return person;
    }

    /// <summary>Makes the chain refuse every event of the step given, the one of an annotation unless another is, from now on: as a broken chain, or with the code given.</summary>
    internal Task RefuseInTheChainAsync(string step = "annotation_recorded", string sqlState = "CE002") =>
        submissions.Database.ExecuteAsSuperuserAsync(
            "CREATE FUNCTION public.zqx_chain_refuses() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $f$ "
            + $"BEGIN RAISE EXCEPTION 'refused' USING ERRCODE = '{sqlState}'; END $f$; "
            + $"CREATE TRIGGER zqx_chain_refuses BEFORE INSERT ON public.custody_event FOR EACH ROW WHEN (NEW.step = '{step}') EXECUTE FUNCTION public.zqx_chain_refuses()");

    /// <summary>Another accepted item of the domain of the session, written after the assignments, so nobody has it.</summary>
    internal async Task<long> ItemNotAssignedAsync()
    {
        var writer = new ContentWriter(submissions.DataSource, submissions.Content).As(ContentActor.Person(SubmissionWorld.Person));
        var item = ItemTexts.PseudonymizedItem("zqx-bruto-b", "zqx-limpo-b", "zqx-pseudonimizado-b");
        return Assert.NotNull((await writer.AddPseudonymizedItemAsync(SubmissionWorld.Domain, SubmissionWorld.Domain, item, Token)).ItemId);
    }

    /// <summary>Gives the person of the session the second reading of the item given, as the opening that drew it does; the campaign of the world waits no day for it.</summary>
    internal Task ReturnAsync(long item) => submissions.Database.RunAsOwnerAsync(
        "ALTER TABLE content.assignment DISABLE TRIGGER assignment_needs_event",
        $"SELECT set_config('app.actor', 'system:copy', false), set_config('app.domain', '{SubmissionWorld.Domain}', false)",
        "INSERT INTO content.assignment (domain_id, person_id, item_id, campaign_id, position, passage, seed) SELECT a.domain_id, a.person_id, a.item_id, a.campaign_id, "
        + "(SELECT max(p.position) + 1 FROM content.assignment p WHERE p.campaign_id = a.campaign_id AND p.person_id = a.person_id), 2, a.seed FROM content.assignment a "
        + string.Create(CultureInfo.InvariantCulture, $"WHERE a.person_id = {SubmissionWorld.Person} AND a.item_id = {item} AND a.passage = 1 AND a.removed_at IS NULL"),
        "SELECT set_config('app.domain', '', false)",
        "ALTER TABLE content.assignment ENABLE ALWAYS TRIGGER assignment_needs_event");

    /// <summary>Takes the assignment of the item given from the person of the session.</summary>
    internal async Task RemoveAssignmentAsync(long item) =>
        Assert.NotEqual(0, await SeededAssignments.TakeAsync(submissions.DataSource, SubmissionWorld.Domain, SubmissionWorld.Person, SubmissionWorld.Person, item));

    /// <summary>The first column of the rows the statement reads as the owner, inside the domain of the session, as the policy of the table asks.</summary>
    internal Task<IReadOnlyList<string>> ReadAsync(string statement) => submissions.StoredAsync(statement);

    public async ValueTask DisposeAsync()
    {
        if (host is not null)
        {
            await host.DisposeAsync();
        }

        await submissions.DisposeAsync();
    }

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync(Token);
        using var body = JsonDocument.Parse(text.Length == 0 ? "{}" : text);
        return body.RootElement.Clone();
    }
}
