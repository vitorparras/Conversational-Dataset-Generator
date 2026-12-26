using System.Globalization;
using Npgsql;

namespace Core.Persistence.Tests.Fixtures;

/// <summary>
/// The campaign behind the tests that are not about it: one open in the domain, with every person and every item there is, written by the owner outside the system (no event of the chain).
/// One opened after another closed carries the assignments of that one. What opens a campaign, what it draws and who reaches it are proven by the tests of the campaign.
/// </summary>
internal static class SeededCampaigns
{
    private static readonly (string Table, string Trigger)[] Guards =
    [
        ("campaign", "campaign_is_of_the_curation"), ("campaign", "campaign_closes_once"), ("campaign", "campaign_needs_event"),
        ("campaign_person", "campaign_person_opens_with_it"), ("campaign_item", "campaign_item_opens_with_it"),
        ("assignment", "assignment_needs_event"),
    ];

    private const string Lacks =
        "SELECT EXISTS (SELECT 1 FROM content.taxonomy_version) AND (NOT EXISTS (SELECT 1 FROM content.campaign WHERE closed_at IS NULL) "
        + "OR EXISTS (SELECT 1 FROM public.person p WHERE NOT EXISTS "
        + "(SELECT 1 FROM content.campaign_person m JOIN content.campaign c ON c.id = m.campaign_id AND c.closed_at IS NULL WHERE m.person_id = p.id)) "
        + "OR EXISTS (SELECT 1 FROM content.item_text t WHERE NOT EXISTS "
        + "(SELECT 1 FROM content.campaign_item i JOIN content.campaign c ON c.id = i.campaign_id AND c.closed_at IS NULL WHERE i.item_id = t.id)))";

    private const string Letters = "'ABCDEFGHJKLMNPQRSTUVWXYZ23456789'";

    // A code of its own for each person, told from the identifier so that the worlds are the same every time.
    private const string Label =
        $"'ZQX-' || substr({Letters}, (p.id / 1024 % 32)::int + 1, 1) || substr({Letters}, (p.id / 32 % 32)::int + 1, 1) || substr({Letters}, (p.id % 32)::int + 1, 1)";

    private static readonly string[] Cover =
    [
        "INSERT INTO content.campaign (domain_id, taxonomy_version, form, pair_percent, repeat_percent, repeat_days, counts_categories, counts_principal, counts_axes, suggestion, stop, "
        + "floor_percent, pairable, drawn_by, seed, opened_by) SELECT v.domain_id, v.version, 'comment', 100, 0, 0, true, true, true, true, 'all_decided', 0, 0, 'code', repeat('0', 64), (SELECT min(id) FROM public.person) "
        + "FROM content.taxonomy_version v WHERE NOT EXISTS (SELECT 1 FROM content.campaign WHERE closed_at IS NULL) ORDER BY v.id DESC LIMIT 1",
        $"INSERT INTO content.campaign_person (domain_id, campaign_id, person_id, label) SELECT c.domain_id, c.id, p.id, {Label} FROM content.campaign c CROSS JOIN public.person p "
        + "WHERE c.closed_at IS NULL ON CONFLICT (campaign_id, person_id) DO NOTHING",
        "INSERT INTO content.campaign_item (domain_id, campaign_id, item_id) SELECT c.domain_id, c.id, t.id FROM content.campaign c JOIN content.item_text t ON t.domain_id = c.domain_id "
        + "WHERE c.closed_at IS NULL ON CONFLICT (campaign_id, item_id) DO NOTHING",
        "INSERT INTO content.assignment (domain_id, person_id, item_id, campaign_id, position, passage, seed) SELECT a.domain_id, a.person_id, a.item_id, c.id, a.position, a.passage, c.seed "
        + "FROM content.campaign c JOIN content.assignment a ON a.campaign_id = (SELECT max(b.id) FROM content.campaign b WHERE b.id < c.id) AND a.removed_at IS NULL "
        + "WHERE c.closed_at IS NULL AND public.function_in(a.person_id, a.domain_id) = 'Anotação' AND NOT EXISTS (SELECT 1 FROM content.assignment d WHERE d.campaign_id = c.id)",
    ];

    /// <summary>Opens a campaign in the domain, if it has a version of the taxonomy and none is open, and puts in the open one every person and item it lacks; with nothing lacking, writes nothing.</summary>
    /// <param name="connectionString">A connection of any role to the migrated database.</param>
    /// <param name="domain">The domain.</param>
    public static async Task CoverAsync(string connectionString, int domain)
    {
        await using var connection = await OwnerAsync(connectionString, domain);
        await using var lacking = new NpgsqlCommand(Lacks, connection);
        if (await lacking.ExecuteScalarAsync(TestContext.Current.CancellationToken) is true)
        {
            await UnguardedAsync(connection, Cover);
        }
    }

    /// <summary>Closes the campaign open in the domain, if there is one, so that another version of the taxonomy can come into force.</summary>
    /// <param name="connectionString">A connection of any role to the migrated database.</param>
    /// <param name="domain">The domain.</param>
    public static async Task CloseAsync(string connectionString, int domain)
    {
        await using var connection = await OwnerAsync(connectionString, domain);
        await UnguardedAsync(connection, "UPDATE content.campaign SET closed_by = opened_by, closed_at = clock_timestamp(), lacking = 0 WHERE closed_at IS NULL");
    }

    private static async Task<NpgsqlConnection> OwnerAsync(string connectionString, int domain)
    {
        var connection = await Sql.OpenAsync(new NpgsqlConnectionStringBuilder((await PostgresFixture.SharedAsync()).OwnerConnectionString)
        {
            Database = new NpgsqlConnectionStringBuilder(connectionString).Database,
            Pooling = false,
        }.ConnectionString);
        await using var scope = new NpgsqlCommand("SELECT set_config('app.actor', 'system:copy', false), set_config('app.domain', @domain, false)", connection);
        _ = scope.Parameters.AddWithValue("domain", domain.ToString(CultureInfo.InvariantCulture));
        _ = await scope.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        return connection;
    }

    private static async Task UnguardedAsync(NpgsqlConnection connection, params string[] statements)
    {
        await using var batch = new NpgsqlBatch(connection);
        foreach (var statement in (string[])
            [
                .. Guards.Select(guard => $"ALTER TABLE content.{guard.Table} DISABLE TRIGGER {guard.Trigger}"), .. statements,
                .. Guards.Select(guard => $"ALTER TABLE content.{guard.Table} ENABLE ALWAYS TRIGGER {guard.Trigger}"),
            ])
        {
            batch.BatchCommands.Add(new NpgsqlBatchCommand(statement));
        }

        _ = await batch.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }
}
