using Core.Persistence.Migrations;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Migrations;

/// <summary>
/// The step of the assignments over a database that already holds accepted items and grants: each accepted item goes to who annotates in its domain, and an item of an open batch, an
/// emptied one, a grant past its end and a grant of another function give nothing. A grant from before the grants said their function counts by the function of the registry.
/// </summary>
[Trait("Category", "Database")]
public sealed class AssignmentStepTests
{
    private const string Step = "202612151000-assignment";

    /// <summary>
    /// The batches 41 (accepted) and 42 (open) of the domain 1 and 43 (accepted) of the domain 2, with the items 7 and 10, emptied, in the first, 8 in the second and 9 in the third;
    /// written as the superuser with the references and the guards of the insert set aside, as the load of a copy puts them back.
    /// </summary>
    private static readonly string Written =
        "INSERT INTO public.domain (name) VALUES ('zqx-dominio-a'), ('zqx-dominio-b'); "
        + "INSERT INTO public.person (name, function_name) VALUES ('zqx-a', 'Anotação'), ('zqx-b', 'Curadoria do acervo'), ('zqx-c', 'Anotação'), ('zqx-d', 'Anotação'), ('zqx-e', 'Anotação'); "
        + "INSERT INTO public.domain_grant (person_id, domain_id, granted_at, expires_at, purpose, term_reference, function_name) "
        + "SELECT v.person, v.domain, now() - interval '9 days', now() + v.days * interval '1 day', 'zqx-finalidade: os testes', 'zqx-termo/1', v.held "
        + "FROM (VALUES (1, 1, 30, 'Anotação'), (2, 1, 30, 'Curadoria do acervo'), (3, 1, -1, 'Anotação'), (4, 2, 30, 'Anotação'), (5, 1, 30, NULL)) AS v (person, domain, days, held); "
        + "BEGIN; SET LOCAL session_replication_role = replica; ALTER TABLE content.ingestion_batch DISABLE TRIGGER USER; ALTER TABLE content.item_text DISABLE TRIGGER USER; "
        + "INSERT INTO content.ingestion_batch (id, domain_id, opened_by, condition, state, closed_at) OVERRIDING SYSTEM VALUE "
        + "VALUES (41, 1, 1, 'known', 'accepted', now()), (42, 1, 1, 'known', 'open', NULL), (43, 2, 1, 'known', 'accepted', now()); "
        + "INSERT INTO content.item_text (id, domain_id, batch_id, raw_text, sanitized_text, dek_epoch, dek_wrapped, sanitization_version, sanitization_trail, sanitization_counts) "
        + $"OVERRIDING SYSTEM VALUE SELECT v.id, v.domain, v.batch, decode('a1', 'hex'), decode('d4', 'hex'), 1, decode('c3', 'hex'), '{ItemTexts.Version}', decode('e5', 'hex'), '{{0}}' "
        + "FROM (VALUES (7, 1, 41), (8, 1, 42), (9, 2, 43), (10, 1, 41)) AS v (id, domain, batch); "
        + "INSERT INTO content.item_listing (domain_id, item_id, batch_id, recorded_at) SELECT domain_id, id, batch_id, recorded_at FROM content.item_text; "
        + "INSERT INTO content.item_emptied (domain_id, item_id) VALUES (1, 10); "
        + "ALTER TABLE content.item_text ENABLE TRIGGER USER; ALTER TABLE content.ingestion_batch ENABLE TRIGGER USER; COMMIT";

    private static MigrationStep Adding => EmbeddedMigrations.Load().Single(step => step.Name == Step);

    [DatabaseFact]
    public async Task EachAcceptedItemGoesToWhoAnnotatesInItsDomain()
    {
        await using var database = await ScratchDatabase.CreateAsync();
        _ = await database.MigrateAsync([.. EmbeddedMigrations.Load().Where(step => step.Version < Adding.Version)]);
        await database.ExecuteAsSuperuserAsync(Written);

        var result = await database.MigrateAsync([.. EmbeddedMigrations.Load().Where(step => step.Version <= Adding.Version)]);

        Assert.Equal((MigrationOutcome.Applied, true), (result.Outcome, result.Applied.Contains(Step)));
        Assert.Equal("1,1,7;1,5,7;2,4,9", await AssignedAsync(database));
    }

    // Read as the superuser, past the row policy of each domain.
    private static async Task<string?> AssignedAsync(ScratchDatabase database)
    {
        await using var connection = await Sql.OpenAsync(database.SuperuserConnectionString);
        await using var command = new NpgsqlCommand(
            "SELECT string_agg(concat_ws(',', domain_id, person_id, item_id, made_by, removed_at), ';' ORDER BY item_id, person_id) FROM content.assignment", connection);
        return await command.ExecuteScalarAsync(TestContext.Current.CancellationToken) as string;
    }
}
