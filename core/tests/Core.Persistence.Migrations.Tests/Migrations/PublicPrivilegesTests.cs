using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Migrations;

/// <summary>
/// What PUBLIC holds once every migration ran (#1186): nothing on a relation of the project, nor on a column of one, nor on the content schema, so that a relation added later with a
/// grant to PUBLIC is caught here and not in a reading by a role that should have none.
/// </summary>
[Trait("Category", "Database")]
public sealed class PublicPrivilegesTests
{
    private const string HeldByPublic =
        "SELECT n.nspname || '.' || c.relname || ': ' || a.privilege_type FROM pg_catalog.pg_class c JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace "
        + "CROSS JOIN LATERAL pg_catalog.aclexplode(c.relacl) a WHERE n.nspname IN ('public', 'content') AND a.grantee = 0 "
        + "UNION ALL SELECT n.nspname || '.' || c.relname || '.' || t.attname || ': ' || a.privilege_type FROM pg_catalog.pg_attribute t "
        + "JOIN pg_catalog.pg_class c ON c.oid = t.attrelid JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace "
        + "CROSS JOIN LATERAL pg_catalog.aclexplode(t.attacl) a WHERE n.nspname IN ('public', 'content') AND a.grantee = 0 "
        + "UNION ALL SELECT n.nspname || ': ' || a.privilege_type FROM pg_catalog.pg_namespace n CROSS JOIN LATERAL pg_catalog.aclexplode(n.nspacl) a "
        + "WHERE n.nspname = 'content' AND a.grantee = 0";

    [DatabaseFact]
    public async Task AfterTheMigrationsPublicHoldsNothingOnTheRelationsTheirColumnsOrTheContentSchema()
    {
        await using var database = await ScratchDatabase.MigratedAsync();

        Assert.Empty(await database.FirstColumnAsOwnerAsync(HeldByPublic));
    }
}
