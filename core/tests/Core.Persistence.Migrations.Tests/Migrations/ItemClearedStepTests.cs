using Core.Persistence.Migrations;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Migrations;

/// <summary>
/// The step 202611261606 over a database that already holds a pseudonymized item in the sample of an open batch, as a copy made before the step comes back: put into a database of
/// its own version, then migrated. The step clears nothing, so the item is withheld and the reading of the sample opens no text of it; with the clearance of its version, the same
/// item is read.
/// </summary>
[Trait("Category", "Database")]
public sealed class ItemClearedStepTests
{
    private const string Step = "202611261606-item-cleared";

    /// <summary>The step the reading of the sample takes at the item, with the domain 1 declared, as the application reads it.</summary>
    private const string StepOfTheItem =
        "WITH declared AS MATERIALIZED (SELECT pg_catalog.set_config('app.actor', 'system:copy', true), pg_catalog.set_config('app.domain', '1', true)) SELECT public.batch_sample_step(41, 1, 7) FROM declared";

    /// <summary>
    /// A batch open with its sample drawn and not reviewed, and in it an item with the raw, the sanitized and the pseudonymized text under a version, written as the superuser with the
    /// references and the guards of the insert set aside, as the load of a copy puts them back; the domain 1 is there before them.
    /// </summary>
    private static readonly string Written =
        "INSERT INTO public.domain (name) VALUES ('zqx-dominio-a'); BEGIN; SET LOCAL session_replication_role = replica; "
        + "ALTER TABLE content.ingestion_batch DISABLE TRIGGER USER; ALTER TABLE content.item_text DISABLE TRIGGER USER; "
        + "INSERT INTO content.ingestion_batch (id, domain_id, opened_by, condition, state, review_sample, sampled_at) OVERRIDING SYSTEM VALUE "
        + "VALUES (41, 1, 1, 'known', 'open', '7', now()); "
        + "INSERT INTO content.item_text (id, domain_id, batch_id, raw_text, sanitized_text, pseudonymized_text, dek_epoch, dek_wrapped, sanitization_version, sanitization_trail, "
        + "sanitization_counts) OVERRIDING SYSTEM VALUE VALUES (7, 1, 41, decode('a1', 'hex'), decode('d4', 'hex'), decode('b2', 'hex'), 1, decode('c3', 'hex'), "
        + $"'{ItemTexts.Version}', decode('e5', 'hex'), '{{0}}'); "
        + "ALTER TABLE content.item_text ENABLE TRIGGER USER; ALTER TABLE content.ingestion_batch ENABLE TRIGGER USER; COMMIT";

    private static MigrationStep Adding => EmbeddedMigrations.Load().Single(step => step.Name == Step);

    [DatabaseFact]
    public async Task AnItemWrittenBeforeTheStepIsWithheldAfterItAndIsReadOnceClearedForItsVersion()
    {
        await using var database = await ScratchDatabase.CreateAsync();
        _ = await database.MigrateAsync([.. EmbeddedMigrations.Load().Where(step => step.Version < Adding.Version)]);
        await database.ExecuteAsSuperuserAsync(Written);

        var result = await database.MigrateAsync(EmbeddedMigrations.Load());
        var withheld = await database.FirstColumnAsOwnerAsync(StepOfTheItem);
        await database.ExecuteAsSuperuserAsync("INSERT INTO content.item_cleared (domain_id, item_id, version) VALUES (1, 7, @version)", ("version", ItemTexts.Version));

        Assert.Equal((MigrationOutcome.Applied, true), (result.Outcome, result.Applied.Contains(Step)));
        Assert.Equal(["withheld"], withheld);
        Assert.Equal(["pseudonymized_text_read"], await database.FirstColumnAsOwnerAsync(StepOfTheItem));
    }
}
