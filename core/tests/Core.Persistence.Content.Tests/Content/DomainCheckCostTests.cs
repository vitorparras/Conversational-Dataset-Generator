using Core.Persistence.Content;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// The cost of the domain check in the row policies (#1313): the grant of the person is looked up once per statement, not once per row the policy filters, over a stock of thousands
/// of batches and over a table of content made after it by the mould of the content tables. The scan of each row is forced, so that a policy that asked for every row would show it.
/// </summary>
[Trait("Category", "Database")]
public sealed class DomainCheckCostTests
{
    private const int Stock = 5_000;

    private const string Policies = "SELECT count(*) FROM pg_catalog.pg_policies WHERE schemaname = 'content' AND policyname = 'domain_isolation'";

    // A policy that calls the function outside a subquery asks the grant once per row.
    private const string PerRow = @" AND NOT (qual ~ 'SELECT\s+(public\.)?declared_domain\(\)' AND with_check ~ 'SELECT\s+(public\.)?declared_domain\(\)')";

    private const string ScansOfTheGrants =
        "SELECT coalesce(sum(seq_scan + coalesce(idx_scan, 0)), 0) FROM pg_stat_xact_user_tables WHERE schemaname = 'public' AND relname = 'domain_grant'";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task DomainCheckIsAskedOncePerStatementOverALargeStock()
    {
        await using var world = await ContentWorld.CreateAsync();
        await world.Database.RunAsOwnerAsync(
        [
            "ALTER TABLE content.ingestion_batch DISABLE TRIGGER batch_is_born_open",
            "ALTER TABLE content.ingestion_batch DISABLE TRIGGER batch_open_needs_event",
            .. Enumerable.Range(1, 2).SelectMany(domain => new[]
            {
                $"SELECT set_config('app.actor', 'system:copy', true), set_config('app.domain', '{domain}', true)",
                $"INSERT INTO content.ingestion_batch (domain_id, state, opened_by, condition, closed_at) SELECT {domain}, 'accepted', (SELECT min(id) FROM public.person), 'restrita', now() FROM generate_series(1, {Stock})",
            }),
            "ALTER TABLE content.ingestion_batch ENABLE ALWAYS TRIGGER batch_is_born_open",
            "ALTER TABLE content.ingestion_batch ENABLE ALWAYS TRIGGER batch_open_needs_event",
        ]);

        var measured = await CountedAsync(world, "content.ingestion_batch");

        Assert.Equal((Stock + 1L, 1L), measured);
    }

    [DatabaseFact]
    public async Task TableMadeByTheMouldAsksTheDomainOncePerStatement()
    {
        await using var world = await ContentWorld.CreateAsync();
        await world.Database.RunAsOwnerAsync(
            "SELECT public.create_content_table('zqx_cost', 'body text NOT NULL')",
            "GRANT SELECT ON content.zqx_cost TO app",
            "SELECT set_config('app.actor', 'system:copy', true), set_config('app.domain', '1', true)",
            "INSERT INTO content.zqx_cost (domain_id, body) SELECT 1, 'zqx-' || n FROM generate_series(1, 3) n",
            "SELECT set_config('app.domain', '2', true)",
            "INSERT INTO content.zqx_cost (domain_id, body) SELECT 2, 'zqx-' || n FROM generate_series(1, 3) n");

        var measured = await CountedAsync(world, "content.zqx_cost");

        Assert.Equal((3L, 1L), measured);
    }

    [DatabaseFact]
    public async Task EveryPolicyOfContentAsksTheDomainInASubquery()
    {
        await using var world = await ContentWorld.CreateAsync(seeded: false);

        var policies = (long)(await world.ScalarAsync(Policies))!;
        var perRow = (long)(await world.ScalarAsync(Policies + PerRow))!;

        Assert.Equal((true, 0L), (policies > 10, perRow));
    }

    /// <summary>The rows of the table a person with a grant in the first domain sees, with every row scanned, and how many times the grants were scanned to decide it.</summary>
    private static async Task<(long Seen, long Scans)> CountedAsync(ContentWorld world, string table)
    {
        var reader = await world.PersonAsync("zqx-active");
        await using var transaction = await ContentTransaction.BeginAsync(world.DataSource, ContentActor.Person(reader), 1, Token);
        await using (var forced = transaction.CreateCommand("SET LOCAL enable_indexscan = off; SET LOCAL enable_bitmapscan = off; SET LOCAL enable_indexonlyscan = off"))
        {
            _ = await forced.ExecuteNonQueryAsync(Token);
        }

        // nosemgrep: sql-concatenation-csharp interpolates only the name of a table, a literal of the calling test.
        await using var count = transaction.CreateCommand($"SELECT count(*) FROM {table}");
        var seen = (long)(await count.ExecuteScalarAsync(Token))!;
        await using var scans = transaction.CreateCommand(ScansOfTheGrants);
        return (seen, Convert.ToInt64(await scans.ExecuteScalarAsync(Token), System.Globalization.CultureInfo.InvariantCulture));
    }
}
