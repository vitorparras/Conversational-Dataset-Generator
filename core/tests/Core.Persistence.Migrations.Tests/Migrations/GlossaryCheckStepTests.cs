using Core.Persistence.Migrations;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Migrations;

/// <summary>The step of the check of the glossary over a database that already holds entries: the ones written before were checked before they were written, and hold; the ones written after wait.</summary>
[Trait("Category", "Database")]
public sealed class GlossaryCheckStepTests
{
    private const string Step = "202612261400-glossary-check";

    /// <summary>Two entries, the second in the place of the first, written as the superuser with the references and the guards of the insert set aside, as the load of a copy puts them back.</summary>
    private const string Written =
        "INSERT INTO public.domain (name) VALUES ('zqx-dominio-a'); BEGIN; SET LOCAL session_replication_role = replica; "
        + "INSERT INTO content.glossary_entry (id, domain_id, term, meaning, usage_context, example, dek_epoch, dek_wrapped, written_by, replaces) OVERRIDING SYSTEM VALUE "
        + "SELECT v.id, 1, '\\xa1', '\\xa2', '\\xa3', '\\xa4', 1, '\\xc3', 1, v.replaces FROM (VALUES (1, NULL::bigint), (2, 1)) AS v (id, replaces); COMMIT";

    private static MigrationStep Adding => EmbeddedMigrations.Load().Single(step => step.Name == Step);

    [DatabaseFact]
    public async Task EntriesOfBeforeHoldAndTheOnesOfAfterWait()
    {
        await using var database = await ScratchDatabase.CreateAsync();
        _ = await database.MigrateAsync([.. EmbeddedMigrations.Load().Where(step => step.Version < Adding.Version)]);
        await database.ExecuteAsSuperuserAsync(Written);

        var result = await database.MigrateAsync(EmbeddedMigrations.Load());

        Assert.Equal((MigrationOutcome.Applied, true), (result.Outcome, result.Applied.Contains(Step)));
        Assert.Equal("1:holds:0,2:holds:0", await ReadAsync(database, "SELECT string_agg(concat_ws(':', id, state, checked_items), ',' ORDER BY id) FROM content.glossary_entry"));
        Assert.Equal(
            "'checking'::text",
            await ReadAsync(
                database,
                "SELECT column_default::text FROM information_schema.columns WHERE table_schema = 'content' AND table_name = 'glossary_entry' AND column_name = 'state'"));
    }

    // Read as the superuser, past the row policy of each domain.
    private static async Task<string?> ReadAsync(ScratchDatabase database, string statement)
    {
        await using var connection = await Sql.OpenAsync(database.SuperuserConnectionString);
        await using var command = new NpgsqlCommand(statement, connection);
        return await command.ExecuteScalarAsync(TestContext.Current.CancellationToken) as string;
    }
}
