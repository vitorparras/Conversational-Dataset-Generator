using Core.Persistence.Migrations;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Migrations;

/// <summary>
/// The step 202612110600 over a database that already holds a batch a submission opened, as a copy made before the step comes back (issue #1205): the step applies, the batch keeps
/// its receipt, and the digest the origin informed stays null in both columns, never a value made up.
/// </summary>
[Trait("Category", "Database")]
public sealed class BatchDeclaredDigestStepTests
{
    private const string Step = "202612110600-batch-declared-digest";

    private const string Received = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    /// <summary>A batch a submission opened, written as the superuser with the references and the guards of the insert set aside, as the load of a copy puts it back.</summary>
    private static readonly string Written =
        "INSERT INTO public.domain (name) VALUES ('zqx-dominio-a'); BEGIN; SET LOCAL session_replication_role = replica; "
        + "ALTER TABLE content.ingestion_batch DISABLE TRIGGER USER; "
        + "INSERT INTO content.ingestion_batch (id, domain_id, opened_by, condition, state, submission, received_bytes, received_digest, origin_state) OVERRIDING SYSTEM VALUE "
        + $"VALUES (41, 1, 1, 'restrita', 'open', '0123456789abcdef0123456789abcdef', 1234, '{Received}', 'unknown'); "
        + "ALTER TABLE content.ingestion_batch ENABLE TRIGGER USER; COMMIT";

    private static MigrationStep Adding => EmbeddedMigrations.Load().Single(step => step.Name == Step);

    [DatabaseFact]
    public async Task ABatchOpenedBeforeTheStepKeepsItsReceiptAndHasNoDeclaredDigest()
    {
        await using var database = await ScratchDatabase.CreateAsync();
        _ = await database.MigrateAsync([.. EmbeddedMigrations.Load().Where(step => step.Version < Adding.Version)]);
        await database.ExecuteAsSuperuserAsync(Written);

        var result = await database.MigrateAsync(EmbeddedMigrations.Load());

        Assert.Equal((MigrationOutcome.Applied, true), (result.Outcome, result.Applied.Contains(Step)));
        Assert.Equal((Received, true, true), await ReadAsync(database));
    }

    /// <summary>The receipt and whether each column of the declared digest is null, read as the superuser, whom the policy of the domains does not hold.</summary>
    private static async Task<(string, bool, bool)> ReadAsync(ScratchDatabase database)
    {
        await using var connection = new NpgsqlConnection(database.SuperuserConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(
            "SELECT received_digest, declared_digest_algorithm IS NULL, declared_digest IS NULL FROM content.ingestion_batch WHERE id = 41", connection);
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        Assert.True(await reader.ReadAsync(TestContext.Current.CancellationToken));
        return (reader.GetString(0), reader.GetBoolean(1), reader.GetBoolean(2));
    }
}
