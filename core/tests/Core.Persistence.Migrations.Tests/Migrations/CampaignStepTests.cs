using Core.Persistence.Migrations;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Migrations;

/// <summary>
/// The step of the campaign over a database that already holds an annotation: the one recorded before is of a trial and stays without a campaign, and one recorded from then on has to have one.
/// </summary>
[Trait("Category", "Database")]
public sealed class CampaignStepTests
{
    private const string Step = "202612181200-campaign";

    /// <summary>An annotation of an item, written as the superuser with the references and the guards of the insert set aside, as the load of a copy puts it back.</summary>
    private const string Annotated =
        "BEGIN; SET LOCAL session_replication_role = replica; ALTER TABLE content.annotation DISABLE TRIGGER USER; "
        + "INSERT INTO content.annotation (domain_id, author_id, taxonomy_version, target_kind, item_id, outcome, categories, principal, principal_derived, axis_values, provenance, "
        + "scope_first_item, scope_last_item, scope_neighbour_read, scope_items_read, support_whole) "
        + "VALUES (1, 1, 'ensaio-1', 'item', 7, 'decided', 'zqx-cat-a', 'zqx-cat-a', false, 'zqx-eixo/alto', 'created', 7, 7, false, 1, true); "
        + "ALTER TABLE content.annotation ENABLE TRIGGER USER; COMMIT";

    private static MigrationStep Adding => EmbeddedMigrations.Load().Single(step => step.Name == Step);

    [DatabaseFact]
    public async Task TrialAnnotationsStayWithoutCampaign()
    {
        await using var database = await ScratchDatabase.CreateAsync();
        _ = await database.MigrateAsync([.. EmbeddedMigrations.Load().Where(step => step.Version < Adding.Version)]);
        await database.ExecuteAsSuperuserAsync("INSERT INTO public.domain (name) VALUES ('zqx-dominio-a')");
        await database.ExecuteAsSuperuserAsync(Annotated);

        var result = await database.MigrateAsync(EmbeddedMigrations.Load());
        var refused = await Assert.ThrowsAsync<PostgresException>(() => database.ExecuteAsSuperuserAsync(Annotated));

        Assert.Equal((MigrationOutcome.Applied, true), (result.Outcome, result.Applied.Contains(Step)));
        Assert.Equal((PostgresErrorCodes.CheckViolation, "annotation_campaign_required"), (refused.SqlState, refused.ConstraintName));
        Assert.Equal("7:none", await CampaignsAsync(database));
    }

    // Read as the superuser, past the row policy of the domain.
    private static async Task<string?> CampaignsAsync(ScratchDatabase database)
    {
        await using var connection = await Sql.OpenAsync(database.SuperuserConnectionString);
        await using var command = new NpgsqlCommand("SELECT string_agg(item_id || ':' || coalesce(campaign_id::text, 'none'), ',') FROM content.annotation", connection);
        return await command.ExecuteScalarAsync(TestContext.Current.CancellationToken) as string;
    }
}
