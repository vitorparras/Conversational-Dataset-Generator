using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Custody;

/// <summary>
/// The function that tells the audit the domain of the item of an event, over a database with two domains, a batch in each, an item in the second and a grant in the second: the answer is
/// the number of the domain and nothing else, whatever domain the session declared, and no table that holds material is read to find it.
/// </summary>
[Trait("Category", "Database")]
public sealed class EventDomainTests
{
    private static readonly string Item = "INSERT INTO content.item_text (domain_id, batch_id, raw_text, sanitized_text, pseudonymized_text, dek_epoch, dek_wrapped, sanitization_version, "
        + $"sanitization_trail, sanitization_counts) VALUES (2, 2, '\x01', '\x02', '\x05', 1, '\x03', '{ItemTexts.Version}', '\x04', '{{0}}')";

    // The pseudonymized text needs its map in the same transaction, as in the other worlds of the tests.
    private const string MapOfTheItem =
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

    private static int? IntOf(NpgsqlDataReader reader, int column) => reader.IsDBNull(column) ? null : reader.GetInt32(column);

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
