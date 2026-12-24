using Core.Persistence.Migrations;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Migrations;

/// <summary>
/// The step of the draw over a database that already holds a campaign and the assignments of the rule before it: what was in force ends, by no person and at the moment of the step, what had
/// ended stays as it was, and who annotates in the campaign of before gets a code.
/// </summary>
[Trait("Category", "Database")]
public sealed class AssignmentDrawStepTests
{
    private const string Step = "202612182100-assignment-draw";

    /// <summary>A campaign of two people and three assignments, one of them removed already, written as the superuser with the references and the guards of the insert set aside.</summary>
    private const string Written =
        "INSERT INTO public.domain (name) VALUES ('zqx-dominio-a'); INSERT INTO public.person (name, function_name) VALUES ('zqx-a', 'Anotação'), ('zqx-b', 'Anotação'); "
        + "BEGIN; SET LOCAL session_replication_role = replica; ALTER TABLE content.campaign DISABLE TRIGGER USER; ALTER TABLE content.campaign_person DISABLE TRIGGER USER; "
        + "ALTER TABLE content.assignment DISABLE TRIGGER USER; "
        + "INSERT INTO content.campaign (id, domain_id, taxonomy_version, form, pair_percent, repeat_percent, repeat_days, counts_categories, counts_principal, counts_axes, suggestion, stop, "
        + "floor_percent, seed, opened_by) OVERRIDING SYSTEM VALUE VALUES (5, 1, 'ensaio-1', 'comment', 20, 0, 0, true, true, true, true, 'all_decided', 0, repeat('0', 64), 1); "
        + "INSERT INTO content.campaign_person (domain_id, campaign_id, person_id) VALUES (1, 5, 1), (1, 5, 2); "
        + "INSERT INTO content.assignment (domain_id, person_id, item_id, removed_by, removed_at) VALUES (1, 1, 7, NULL, NULL), (1, 2, 7, NULL, NULL), (1, 1, 8, 2, '2026-01-02T00:00:00Z'); "
        + "ALTER TABLE content.assignment ENABLE TRIGGER USER; ALTER TABLE content.campaign_person ENABLE TRIGGER USER; ALTER TABLE content.campaign ENABLE TRIGGER USER; COMMIT";

    private static MigrationStep Adding => EmbeddedMigrations.Load().Single(step => step.Name == Step);

    [DatabaseFact]
    public async Task OldAssignmentsAreEnded()
    {
        await using var database = await MigratedAsync();
        await using var ended = new NpgsqlCommand(
            "SELECT string_agg(concat_ws(':', person_id, item_id, coalesce(removed_by::text, '-'), CASE WHEN removed_at > now() - interval '1 hour' THEN 'ended' "
            + "ELSE to_char(removed_at AT TIME ZONE 'UTC', 'YYYY-MM-DD') END), ',' ORDER BY person_id, item_id) FROM content.assignment WHERE campaign_id IS NULL");

        Assert.Equal("1:7:-:ended,1:8:2:2026-01-02,2:7:-:ended", await ReadAsync(database, ended));
    }

    [DatabaseFact]
    public async Task PeopleOfTheCampaignOfBeforeGetACode()
    {
        await using var database = await MigratedAsync();
        await using var codes = new NpgsqlCommand("SELECT count(DISTINCT label) || ':' || bool_and(label ~ '^[A-HJ-NP-Z2-9]{3}-[A-HJ-NP-Z2-9]{3}$') FROM content.campaign_person");
        await using var pairable = new NpgsqlCommand("SELECT string_agg(pairable::text, ',') FROM content.campaign");

        Assert.Equal("2:true", await ReadAsync(database, codes));
        Assert.Equal("0", await ReadAsync(database, pairable));
    }

    private static async Task<ScratchDatabase> MigratedAsync()
    {
        var database = await ScratchDatabase.CreateAsync();
        _ = await database.MigrateAsync([.. EmbeddedMigrations.Load().Where(step => step.Version < Adding.Version)]);
        await database.ExecuteAsSuperuserAsync(Written);
        var result = await database.MigrateAsync(EmbeddedMigrations.Load());
        Assert.Equal((MigrationOutcome.Applied, true), (result.Outcome, result.Applied.Contains(Step)));
        return database;
    }

    // Read as the superuser, past the row policy of the domain.
    private static async Task<string?> ReadAsync(ScratchDatabase database, NpgsqlCommand command)
    {
        await using var connection = await Sql.OpenAsync(database.SuperuserConnectionString);
        command.Connection = connection;
        return await command.ExecuteScalarAsync(TestContext.Current.CancellationToken) as string;
    }
}
