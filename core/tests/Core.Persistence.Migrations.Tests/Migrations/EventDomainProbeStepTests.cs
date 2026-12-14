using Core.Persistence.Migrations;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Migrations;

/// <summary>
/// The step 202612140600 (#1313): a default privilege of the schema hands every table the owner makes to another role, as the read-only role of the operation may have; the table of
/// the token of the probe is taken back from that role as the step makes it, while the other tables stay as the default privilege left them.
/// </summary>
[Trait("Category", "Database")]
public sealed class EventDomainProbeStepTests
{
    [DatabaseFact]
    public async Task RoleGivenEveryTableByDefaultDoesNotKeepTheTableOfTheProbe()
    {
        await using var database = await ScratchDatabase.CreateAsync();
        await using var reader = await database.CreateBareRoleAsync();
        await database.RunAsOwnerAsync($"ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT SELECT ON TABLES TO {reader.Name}");

        _ = await database.MigrateAsync(EmbeddedMigrations.Load());

        Assert.Equal(
            ["false|true"],
            await database.FirstColumnAsOwnerAsync(
                $"SELECT has_table_privilege('{reader.Name}', 'public.event_domain_probe', 'SELECT') || '|' || has_table_privilege('{reader.Name}', 'public.domain', 'SELECT')"));
    }
}
