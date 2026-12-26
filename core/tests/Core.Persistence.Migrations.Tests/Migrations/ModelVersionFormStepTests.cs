using Core.Persistence.Migrations;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Migrations;

/// <summary>The step of the form of the version of the model over a database that already holds items: the same model and version in the form, none where there was no version, and the guard kept.</summary>
[Trait("Category", "Database")]
public sealed class ModelVersionFormStepTests
{
    private const string Step = "202612261700-model-version-form";

    /// <summary>Four items in two domains, each with its version, written as the superuser with the references and the guards of the insert set aside, as the load of a copy puts them back.</summary>
    private static readonly string Written =
        "INSERT INTO public.domain (name) VALUES ('zqx-dominio-a'), ('zqx-dominio-b'); BEGIN; SET LOCAL session_replication_role = replica; ALTER TABLE content.item_text DISABLE TRIGGER USER; "
        + "INSERT INTO content.item_text (id, domain_id, batch_id, raw_text, sanitized_text, dek_epoch, dek_wrapped, sanitization_version, sanitization_trail, sanitization_counts, losses, "
        + "model_version, contract_version) OVERRIDING SYSTEM VALUE SELECT v.id, v.domain, 40 + v.domain, decode('a1', 'hex'), decode('d4', 'hex'), 1, decode('c3', 'hex'), "
        + $"'{ItemTexts.Version}', decode('e5', 'hex'), '{{0}}', '', v.model, '2' "
        + "FROM (VALUES (7, 1, 'zqx_model-3.8.0'), (8, 2, 'zqx-model@7'), (9, 2, 'zqx model'), (10, 1, NULL)) AS v (id, domain, model); "
        + "ALTER TABLE content.item_text ENABLE TRIGGER USER; ALTER TABLE content.item_text ENABLE ALWAYS TRIGGER item_versions_are_never_changed; COMMIT";

    private static MigrationStep Forming => EmbeddedMigrations.Load().Single(step => step.Name == Step);

    [DatabaseFact]
    public async Task VersionsOfBeforeTakeTheFormInEveryDomainAndStillNeverChange()
    {
        await using var database = await ScratchDatabase.CreateAsync();
        _ = await database.MigrateAsync([.. EmbeddedMigrations.Load().Where(step => step.Version < Forming.Version)]);
        await database.ExecuteAsSuperuserAsync(Written);

        var result = await database.MigrateAsync(EmbeddedMigrations.Load());

        Assert.Equal((MigrationOutcome.Applied, true), (result.Outcome, result.Applied.Contains(Step)));
        Assert.Equal("7:zqx_model@3.8.0,8:zqx-model@7,9:-,10:-", await ReadAsync(database, "SELECT string_agg(id || ':' || coalesce(model_version, '-'), ',' ORDER BY id) FROM content.item_text"));
        Assert.Equal("A", await ReadAsync(database, "SELECT tgenabled::text FROM pg_trigger WHERE tgname = 'item_versions_are_never_changed'"));
    }

    // Read as the superuser, past the row policy of each domain.
    private static async Task<string?> ReadAsync(ScratchDatabase database, string statement)
    {
        await using var connection = await Sql.OpenAsync(database.SuperuserConnectionString);
        await using var command = new NpgsqlCommand(statement, connection);
        return await command.ExecuteScalarAsync(TestContext.Current.CancellationToken) as string;
    }
}
