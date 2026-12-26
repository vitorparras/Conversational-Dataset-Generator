using Core.Persistence.Migrations;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Migrations;

/// <summary>
/// The step of the code over a database that already holds items in two domains and a campaign: each item gets a code of its own, the same in the list of the items, and the campaign says it
/// was drawn by the number.
/// </summary>
[Trait("Category", "Database")]
public sealed class ItemCodeStepTests
{
    private const string Step = "202612261100-item-code";

    /// <summary>Three items in two domains and a campaign, written as the superuser with the references and the guards of the insert set aside, as the load of a copy puts them back.</summary>
    private static readonly string Written =
        "INSERT INTO public.domain (name) VALUES ('zqx-dominio-a'), ('zqx-dominio-b'); BEGIN; SET LOCAL session_replication_role = replica; "
        + "ALTER TABLE content.item_text DISABLE TRIGGER USER; ALTER TABLE content.campaign DISABLE TRIGGER USER; "
        + "INSERT INTO content.item_text (id, domain_id, batch_id, raw_text, sanitized_text, dek_epoch, dek_wrapped, sanitization_version, sanitization_trail, sanitization_counts, losses) "
        + "OVERRIDING SYSTEM VALUE SELECT v.id, v.domain, 40 + v.domain, decode('a1', 'hex'), decode('d4', 'hex'), 1, decode('c3', 'hex'), "
        + $"'{ItemTexts.Version}', decode('e5', 'hex'), '{{0}}', '' FROM (VALUES (7, 1), (8, 1), (9, 2)) AS v (id, domain); "
        + "INSERT INTO content.item_listing (domain_id, item_id, batch_id, recorded_at) SELECT domain_id, id, batch_id, recorded_at FROM content.item_text; "
        + "INSERT INTO content.campaign (domain_id, taxonomy_version, form, pair_percent, repeat_percent, repeat_days, counts_categories, counts_principal, counts_axes, suggestion, stop, "
        + "floor_percent, pairable, seed, opened_by) VALUES (1, 'ensaio-1', 'comment', 20, 0, 0, true, true, true, true, 'all_decided', 0, 0, repeat('0', 64), 1); "
        + "ALTER TABLE content.campaign ENABLE TRIGGER USER; ALTER TABLE content.item_text ENABLE TRIGGER USER; COMMIT";

    private static MigrationStep Adding => EmbeddedMigrations.Load().Single(step => step.Name == Step);

    [DatabaseFact]
    public async Task ItemsOfBeforeGetACodeAndTheCampaignOfBeforeStaysDrawnByTheNumber()
    {
        await using var database = await ScratchDatabase.CreateAsync();
        _ = await database.MigrateAsync([.. EmbeddedMigrations.Load().Where(step => step.Version < Adding.Version)]);
        await database.ExecuteAsSuperuserAsync(Written);

        var result = await database.MigrateAsync(EmbeddedMigrations.Load());

        Assert.Equal((MigrationOutcome.Applied, true), (result.Outcome, result.Applied.Contains(Step)));
        Assert.Equal(
            "3:3:true",
            await ReadAsync(
                database,
                "SELECT count(*) || ':' || count(DISTINCT t.code) || ':' || bool_and(t.code ~ '^[A-HJ-NP-Z2-9]{16}$') "
                + "FROM content.item_text t JOIN content.item_listing l ON l.item_id = t.id AND l.code = t.code"));
        Assert.Equal("number", await ReadAsync(database, "SELECT string_agg(drawn_by, ',') FROM content.campaign"));
        Assert.Null(await ReadAsync(
            database, "SELECT column_default::text FROM information_schema.columns WHERE table_schema = 'content' AND table_name = 'campaign' AND column_name = 'drawn_by'"));
    }

    // Read as the superuser, past the row policy of each domain.
    private static async Task<string?> ReadAsync(ScratchDatabase database, string statement)
    {
        await using var connection = await Sql.OpenAsync(database.SuperuserConnectionString);
        await using var command = new NpgsqlCommand(statement, connection);
        return await command.ExecuteScalarAsync(TestContext.Current.CancellationToken) as string;
    }
}
