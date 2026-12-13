using Core.Persistence.Migrations;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Migrations;

/// <summary>
/// The step 202612110400 over a database that already holds an item, as a copy made before the step comes back: put into a database of its own version, then migrated. The item keeps
/// no version of the recognizer, as none was recorded when it was written; the step makes none up.
/// </summary>
[Trait("Category", "Database")]
public sealed class ItemRecognizerVersionsStepTests
{
    private const string Step = "202612110400-item-recognizer-versions";

    /// <summary>The model and the contract of the item, - for none, read as the owner with the domain 1 declared, as the application reads it.</summary>
    private const string VersionsOfTheItem =
        "WITH declared AS MATERIALIZED (SELECT pg_catalog.set_config('app.actor', 'system:copy', true), pg_catalog.set_config('app.domain', '1', true), pg_catalog.set_config('app.content_scope', 'system', true)) "
        + "SELECT (SELECT coalesce(model_version, '-') || '|' || coalesce(contract_version, '-') FROM content.item_text WHERE id = 7) FROM declared";

    /// <summary>
    /// A batch and in it an item with the raw, the sanitized and the pseudonymized text under a version, written as the superuser with the references and the guards of the insert set
    /// aside, as the load of a copy puts them back; the domain 1 is there before them.
    /// </summary>
    private static readonly string Written =
        "INSERT INTO public.domain (name) VALUES ('zqx-dominio-a'); BEGIN; SET LOCAL session_replication_role = replica; "
        + "ALTER TABLE content.ingestion_batch DISABLE TRIGGER USER; ALTER TABLE content.item_text DISABLE TRIGGER USER; "
        + "INSERT INTO content.ingestion_batch (id, domain_id, opened_by, condition, state) OVERRIDING SYSTEM VALUE VALUES (41, 1, 1, 'known', 'open'); "
        + "INSERT INTO content.item_text (id, domain_id, batch_id, raw_text, sanitized_text, pseudonymized_text, dek_epoch, dek_wrapped, sanitization_version, sanitization_trail, "
        + "sanitization_counts) OVERRIDING SYSTEM VALUE VALUES (7, 1, 41, decode('a1', 'hex'), decode('d4', 'hex'), decode('b2', 'hex'), 1, decode('c3', 'hex'), "
        + $"'{ItemTexts.Version}', decode('e5', 'hex'), '{{0}}'); "
        + "ALTER TABLE content.item_text ENABLE TRIGGER USER; ALTER TABLE content.ingestion_batch ENABLE TRIGGER USER; COMMIT";

    private static MigrationStep Adding => EmbeddedMigrations.Load().Single(step => step.Name == Step);

    [DatabaseFact]
    public async Task AnItemWrittenBeforeTheStepKeepsNoVersionOfTheRecognizer()
    {
        await using var database = await ScratchDatabase.CreateAsync();
        _ = await database.MigrateAsync([.. EmbeddedMigrations.Load().Where(step => step.Version < Adding.Version)]);
        await database.ExecuteAsSuperuserAsync(Written);

        var result = await database.MigrateAsync(EmbeddedMigrations.Load());

        Assert.Equal((MigrationOutcome.Applied, true), (result.Outcome, result.Applied.Contains(Step)));
        Assert.Equal(["-|-"], await database.FirstColumnAsOwnerAsync(VersionsOfTheItem));
    }
}
