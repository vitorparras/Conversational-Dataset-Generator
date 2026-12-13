using Core.Persistence.Migrations;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Migrations;

/// <summary>
/// The step 202612131600 over a database that already holds items in two domains, as a copy made before the step comes back: each item gets its row in the list, with its domain, batch,
/// entrance and form.
/// </summary>
[Trait("Category", "Database")]
public sealed class ItemListingStepTests
{
    private const string Step = "202612131600-item-listing";

    /// <summary>The rows of the list beside the items they describe, read as the superuser, past the row policy of each domain.</summary>
    private const string Listed =
        "SELECT l.domain_id || ',' || l.item_id || ',' || l.batch_id || ',' || (l.recorded_at = t.recorded_at) || ',' || COALESCE(l.accommodated_into, '-') "
        + "FROM content.item_listing l JOIN content.item_text t ON t.id = l.item_id ORDER BY l.item_id";

    /// <summary>
    /// A batch open in each of two domains, and in each an item, the second accommodated into a document, written as the superuser with the references and the guards of the insert set
    /// aside, as the load of a copy puts them back.
    /// </summary>
    private static readonly string Written =
        "INSERT INTO public.domain (name) VALUES ('zqx-dominio-a'), ('zqx-dominio-b'); BEGIN; SET LOCAL session_replication_role = replica; "
        + "ALTER TABLE content.ingestion_batch DISABLE TRIGGER USER; ALTER TABLE content.item_text DISABLE TRIGGER USER; "
        + "INSERT INTO content.ingestion_batch (id, domain_id, opened_by, condition, state) OVERRIDING SYSTEM VALUE VALUES (41, 1, 1, 'known', 'open'), (42, 2, 1, 'known', 'open'); "
        + "INSERT INTO content.item_text (id, domain_id, batch_id, raw_text, sanitized_text, dek_epoch, dek_wrapped, sanitization_version, sanitization_trail, sanitization_counts, "
        + "accommodated_into, losses) OVERRIDING SYSTEM VALUE VALUES "
        + $"(7, 1, 41, decode('a1', 'hex'), decode('d4', 'hex'), 1, decode('c3', 'hex'), '{ItemTexts.Version}', decode('e5', 'hex'), '{{0}}', NULL, ''), "
        + $"(8, 2, 42, decode('a1', 'hex'), decode('d4', 'hex'), 1, decode('c3', 'hex'), '{ItemTexts.Version}', decode('e5', 'hex'), '{{0}}', 'document', 'zqx_loss'); "
        + "ALTER TABLE content.item_text ENABLE TRIGGER USER; ALTER TABLE content.ingestion_batch ENABLE TRIGGER USER; COMMIT";

    private static MigrationStep Adding => EmbeddedMigrations.Load().Single(step => step.Name == Step);

    [DatabaseFact]
    public async Task EachItemWrittenBeforeTheStepGetsItsRowInTheListWithItsDomainBatchEntranceAndForm()
    {
        await using var database = await ScratchDatabase.CreateAsync();
        _ = await database.MigrateAsync([.. EmbeddedMigrations.Load().Where(step => step.Version < Adding.Version)]);
        await database.ExecuteAsSuperuserAsync(Written);

        var result = await database.MigrateAsync(EmbeddedMigrations.Load());

        Assert.Equal((MigrationOutcome.Applied, true), (result.Outcome, result.Applied.Contains(Step)));
        Assert.Equal(["1,7,41,true,-", "2,8,42,true,document"], await ListedAsync(database));
    }

    private static async Task<IReadOnlyList<string>> ListedAsync(ScratchDatabase database)
    {
        await using var connection = new NpgsqlConnection(database.SuperuserConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(Listed, connection);
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var rows = new List<string>();
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            rows.Add(reader.GetString(0));
        }

        return rows;
    }
}
