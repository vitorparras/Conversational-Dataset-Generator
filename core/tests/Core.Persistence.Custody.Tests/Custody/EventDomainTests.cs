using System.Diagnostics;
using System.Globalization;
using Core.Persistence.Custody;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Custody;

/// <summary>
/// The function that tells the audit the domain of the item of an event, over a database with two domains, a batch in each, an item in the second and a grant in the second: the answer is
/// the number of the domain and nothing else, whatever domain the session declared, and no table that holds material is read to find it. The function that lists the items of one
/// domain, which the filter of the audit by domain uses, answers only identifiers, and the page filtered by domain finds the domain only of the events it shows and lists the
/// items of the domain once, over a large stock too.
/// </summary>
[Trait("Category", "Database")]
public sealed class EventDomainTests
{
    internal static readonly string Item = "INSERT INTO content.item_text (domain_id, batch_id, raw_text, sanitized_text, pseudonymized_text, dek_epoch, dek_wrapped, sanitization_version, "
        + $"sanitization_trail, sanitization_counts) VALUES (2, 2, '\x01', '\x02', '\x05', 1, '\x03', '{ItemTexts.Version}', '\x04', '{{0}}')";

    // The pseudonymized text needs its map in the same transaction, as in the other worlds of the tests.
    internal const string MapOfTheItem =
        "INSERT INTO content.reversal_map (domain_id, batch_id, item_id, entries, dek_epoch, dek_wrapped) SELECT domain_id, batch_id, id, '\x06', 1, '\x07' FROM content.item_text";

    private const string Grant = "INSERT INTO public.domain_grant (person_id, domain_id, expires_at, purpose, term_reference, function_name) "
        + "SELECT id, 2, now() + interval '30 days', 'zqx-finalidade', 'zqx-termo/1', 'Anotação' FROM public.person WHERE name = 'zqx-annotator'";

    private const string Answers = """
        SELECT public.event_domain('item_text', 1), public.event_domain('ingestion_batch', 2), public.event_domain('domain_grant', (SELECT max(id) FROM public.domain_grant)),
               public.event_domain('domain', 2), public.event_domain('person', 1), public.event_domain('item_text', 999), public.event_domain('reversal_map', 1),
               current_setting('app.domain', true), pg_typeof(public.event_domain('domain', 2))::text, current_setting('app.actor', true),
               coalesce(current_setting('app.event_domain_probe', true), '')
        """;

    private const string ScansOfMaterial = """
        SELECT coalesce(sum(seq_scan + coalesce(idx_scan, 0)) FILTER (WHERE relname IN ('item_text', 'reversal_map', 'batch_origin')), 0),
               coalesce(sum(seq_scan + coalesce(idx_scan, 0)) FILTER (WHERE relname = 'item_listing'), 0)
        FROM pg_stat_xact_user_tables WHERE schemaname = 'content'
        """;

    private const string Listed = """
        SELECT (SELECT coalesce(string_agg(i.item_kind || ':' || i.item_id, ',' ORDER BY i.item_kind, i.item_id), '') FROM public.domain_event_items(2) i),
               (SELECT coalesce(string_agg(i.item_kind || ':' || i.item_id, ',' ORDER BY i.item_kind, i.item_id), '') FROM public.domain_event_items(1) i),
               (SELECT coalesce(string_agg(i.item_kind || ':' || i.item_id, ',' ORDER BY i.item_kind, i.item_id), '') FROM public.domain_event_items(NULL) i),
               (SELECT coalesce(string_agg(i.item_kind || ':' || i.item_id, ',' ORDER BY i.item_kind, i.item_id), '') FROM public.domain_event_items(999) i),
               current_setting('app.domain', true) || '|' || current_setting('app.actor', true) || '|' || coalesce(current_setting('app.event_domain_probe', true), '')
        """;

    private const string Runners = """
        SELECT p.proname || ':' || string_agg(CASE WHEN a.grantee = 0 THEN 'PUBLIC' ELSE pg_get_userbyid(a.grantee) END, ',' ORDER BY CASE WHEN a.grantee = 0 THEN 'PUBLIC' ELSE pg_get_userbyid(a.grantee) END)
        FROM pg_proc p CROSS JOIN LATERAL aclexplode(p.proacl) a
        WHERE p.pronamespace = 'public'::regnamespace AND p.proname IN ('event_domain', 'domain_event_items') AND a.privilege_type = 'EXECUTE'
        GROUP BY p.proname ORDER BY p.proname
        """;

    // A copy of the function under another name, with the parameters qualified by the new name, so the original can be replaced by one that counts the calls and then asks the copy.
    private const string CopyOfTheFunction = """
        DO $copy$
        BEGIN
            EXECUTE replace(replace(pg_catalog.pg_get_functiondef('public.event_domain(text, bigint)'::regprocedure),
                'public.event_domain(', 'public.zqx_event_domain('), 'event_domain.item_id', 'zqx_event_domain.item_id');
        END
        $copy$
        """;

    private const string GrantedEvent = "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, reference) "
        + "SELECT NULL, true, 'domain_grant', g.id, 'domain_granted', 'administrative_act', g.term_reference FROM public.domain_grant g WHERE g.domain_id = 2";

    private const string RefusedEvent = "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, reference) "
        + "SELECT id, false, 'person', id, 'access_refused', 'route_not_reached', 'zqx-rota-recusada' FROM public.person WHERE name = 'zqx-annotator'";

    // The same as the copy of the function of the domain, for the function that lists the items of one domain; its parameter is not qualified, so only the name changes.
    private const string CopyOfTheListing = """
        DO $copy$
        BEGIN
            EXECUTE replace(pg_catalog.pg_get_functiondef('public.domain_event_items(integer)'::regprocedure), 'public.domain_event_items(', 'public.zqx_domain_event_items(');
        END
        $copy$
        """;

    private const int Stock = 20_000;

    private const string StockByDomain = "SELECT count(*) FILTER (WHERE g.domain_id = 1) || ',' || count(*) FILTER (WHERE g.domain_id = 2) FROM public.custody_event e "
        + "JOIN public.domain_grant g ON e.item_kind = 'domain_grant' AND g.id = e.item_id";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task EventDomainReturnsOnlyTheDomain()
    {
        await using var database = await WorldAsync();
        await using var source = NpgsqlDataSource.Create(database.AppConnectionString);
        await using var connection = await source.OpenConnectionAsync(Token);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await using (var declare = new NpgsqlCommand("SELECT set_config('app.domain', '1', true), set_config('app.actor', 'person:7', true)", connection, transaction))
        {
            _ = await declare.ExecuteScalarAsync(Token);
        }

        await using var command = new NpgsqlCommand(Answers, connection, transaction);
        await using var reader = await command.ExecuteReaderAsync(Token);
        Assert.True(await reader.ReadAsync(Token));

        Assert.Equal(
            ((int?)2, (int?)2, (int?)2, (int?)2, (int?)null, (int?)null, (int?)null, "1", "integer", "person:7", string.Empty),
            (IntOf(reader, 0), IntOf(reader, 1), IntOf(reader, 2), IntOf(reader, 3), IntOf(reader, 4), IntOf(reader, 5), IntOf(reader, 6), reader.GetString(7), reader.GetString(8),
                reader.GetString(9), reader.GetString(10)));
    }

    [DatabaseFact]
    public async Task EventDomainReadsNoContentColumn()
    {
        await using var database = await WorldAsync();
        await using var source = NpgsqlDataSource.Create(database.AppConnectionString);
        await using var connection = await source.OpenConnectionAsync(Token);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await using (var ask = new NpgsqlCommand(Answers, connection, transaction))
        {
            _ = await ask.ExecuteScalarAsync(Token);
        }

        await using var command = new NpgsqlCommand(ScansOfMaterial, connection, transaction);
        await using var reader = await command.ExecuteReaderAsync(Token);
        Assert.True(await reader.ReadAsync(Token));

        Assert.Equal(0L, reader.GetInt64(0));
        Assert.True(reader.GetInt64(1) > 0, "the listing of the items is where the domain of an item is found, so its scans show the function was observed");
    }

    [DatabaseFact]
    public async Task DomainEventItemsListsOnlyTheIdentifiersOfTheItemsOfTheDomainAndGivesBackWhatWasDeclared()
    {
        await using var database = await WorldAsync();
        await using var source = NpgsqlDataSource.Create(database.AppConnectionString);
        await using var connection = await source.OpenConnectionAsync(Token);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await using (var declare = new NpgsqlCommand("SELECT set_config('app.domain', '7', true), set_config('app.actor', 'person:7', true)", connection, transaction))
        {
            _ = await declare.ExecuteScalarAsync(Token);
        }

        await using var command = new NpgsqlCommand(Listed, connection, transaction);
        await using var reader = await command.ExecuteReaderAsync(Token);
        Assert.True(await reader.ReadAsync(Token));
        var grant = await GrantAsync(database);

        Assert.Equal(
            ($"domain:2,domain_grant:{grant},ingestion_batch:2,item_text:1", "domain:1,ingestion_batch:1", string.Empty, string.Empty, "7|person:7|"),
            (reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4)));
    }

    [DatabaseFact]
    public async Task DomainEventItemsReadsNoContentColumn()
    {
        await using var database = await WorldAsync();
        await using var source = NpgsqlDataSource.Create(database.AppConnectionString);
        await using var connection = await source.OpenConnectionAsync(Token);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await using (var ask = new NpgsqlCommand(Listed, connection, transaction))
        {
            _ = await ask.ExecuteScalarAsync(Token);
        }

        await using var command = new NpgsqlCommand(ScansOfMaterial, connection, transaction);
        await using var reader = await command.ExecuteReaderAsync(Token);
        Assert.True(await reader.ReadAsync(Token));

        Assert.Equal(0L, reader.GetInt64(0));
        Assert.True(reader.GetInt64(1) > 0, "the listing of the items is where the items of a domain are found, so its scans show the function was observed");
    }

    /// <summary>Only the owner, for the triggers of the chain, and the application, for the screen of the audit, run the two functions; nobody else, and not PUBLIC.</summary>
    [DatabaseFact]
    public async Task OnlyTheOwnerAndTheApplicationRunTheFunctionsOfTheDomainOfAnEvent()
    {
        await using var database = await ScratchDatabase.MigratedAsync();

        Assert.Equal(["domain_event_items:app,owner", "event_domain:app,owner"], await database.FirstColumnAsOwnerAsync(Runners));
    }

    /// <summary>
    /// The page filtered by the second domain, one line long, over many newer events of no domain and one older of the second: the domain of each event is found only for the line
    /// shown, never for the events the filter leaves out.
    /// </summary>
    [DatabaseFact]
    public async Task PageFilteredByDomainFindsTheDomainOnlyOfTheLinesItShows()
    {
        await using var database = await WorldAsync();
        await database.RunAsOwnerAsync([GrantedEvent, .. Enumerable.Repeat(RefusedEvent, 30)]);
        await database.RunAsOwnerAsync(
            "CREATE TABLE public.zqx_calls (called integer)",
            "GRANT INSERT ON public.zqx_calls TO app",
            CopyOfTheFunction,
            "GRANT EXECUTE ON FUNCTION public.zqx_event_domain(text, bigint) TO app",
            "CREATE OR REPLACE FUNCTION public.event_domain(item_kind text, item_id bigint) RETURNS integer LANGUAGE plpgsql VOLATILE AS "
            + "$zqx$ BEGIN INSERT INTO public.zqx_calls VALUES (1); RETURN public.zqx_event_domain(item_kind, item_id); END $zqx$");
        await using var source = NpgsqlDataSource.Create(database.AppConnectionString);

        var page = await new AccessSeries(source).PageAsync(new AccessFilter(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1)) { Domain = "zqx-domain-b", Take = 1 }, Token);

        Assert.Equal((CustodyStep.DomainGranted, "zqx-domain-b"), (Assert.Single(page).Step, page[0].Domain));
        Assert.Equal(["1"], await database.FirstColumnAsOwnerAsync("SELECT count(*)::text FROM public.zqx_calls"));
    }

    /// <summary>
    /// The page filtered by the second domain over a stock of twenty thousand events of grants in each of the two domains: the items of the domain are listed once for the query, and
    /// the time the page took is written to the output of the test, with no bound, since the time of a shared machine of the integration varies.
    /// </summary>
    [DatabaseFact]
    public async Task PageFilteredByDomainOverALargeStockListsTheItemsOfTheDomainOnce()
    {
        await using var database = await WorldAsync();
        await database.RunAsOwnerAsync(
            Grant.Replace("SELECT id, 2,", "SELECT id, 1,", StringComparison.Ordinal),
            GrantedEvent.Replace("WHERE g.domain_id = 2", $"CROSS JOIN generate_series(1, {Stock}) WHERE g.domain_id IN (1, 2)", StringComparison.Ordinal),
            "ANALYZE public.custody_event",
            "CREATE TABLE public.zqx_listings (called integer)",
            "GRANT INSERT ON public.zqx_listings TO app",
            CopyOfTheListing,
            "GRANT EXECUTE ON FUNCTION public.zqx_domain_event_items(integer) TO app",
            "CREATE OR REPLACE FUNCTION public.domain_event_items(of_domain integer) RETURNS TABLE (item_kind text, item_id bigint) LANGUAGE plpgsql VOLATILE AS "
            + "$zqx$ BEGIN INSERT INTO public.zqx_listings VALUES (1); RETURN QUERY SELECT * FROM public.zqx_domain_event_items(of_domain); END $zqx$");
        await using var source = NpgsqlDataSource.Create(database.AppConnectionString);
        var filter = new AccessFilter(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1)) { Domain = "zqx-domain-b" };

        var clock = Stopwatch.StartNew();
        var page = await new AccessSeries(source).PageAsync(filter, Token);
        clock.Stop();
        TestContext.Current.TestOutputHelper!.WriteLine(string.Create(
            CultureInfo.InvariantCulture, $"page filtered by domain over {2 * Stock} events: {clock.Elapsed.TotalMilliseconds:F0} ms"));

        Assert.Equal(filter.Take, page.Count);
        Assert.Equal(["zqx-domain-b"], page.Select(line => line.Domain).Distinct());
        Assert.Equal(["1"], await database.FirstColumnAsOwnerAsync("SELECT count(*)::text FROM public.zqx_listings"));
        Assert.Equal([$"{Stock},{Stock}"], await database.FirstColumnAsOwnerAsync(StockByDomain));
    }

    private static int? IntOf(NpgsqlDataReader reader, int column) => reader.IsDBNull(column) ? null : reader.GetInt32(column);

    private static async Task<string> GrantAsync(ScratchDatabase database) => Assert.Single(await database.FirstColumnAsOwnerAsync("SELECT max(id)::text FROM public.domain_grant"));

    private static async Task<ScratchDatabase> WorldAsync()
    {
        var database = await ScratchDatabase.MigratedAsync();
        await database.RunAsOwnerAsync(
            "INSERT INTO public.domain (name) VALUES ('zqx-domain-a'), ('zqx-domain-b')",
            "INSERT INTO public.person (name, function_name) VALUES ('zqx-annotator', 'Anotação')");
        await database.RunAsOwnerAsync([.. SeededBatches.Statements(1, 2), "SELECT set_config('app.actor', 'system:copy', true), set_config('app.domain', '2', true)", ItemTexts.VersionRow(2), Item, MapOfTheItem, Grant]);
        return database;
    }
}
