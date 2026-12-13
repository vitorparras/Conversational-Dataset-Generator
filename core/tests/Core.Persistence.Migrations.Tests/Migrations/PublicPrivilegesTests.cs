using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Migrations;

/// <summary>
/// What PUBLIC holds once every migration ran (#1186): nothing on a relation of the project, nor on a column of one, nor on the content schema, so that a relation added later with a
/// grant to PUBLIC is caught here and not in a reading by a role that should have none. Nor the execution of a function that runs as its owner (SECURITY DEFINER) in either schema:
/// a new one that leaves PUBLIC's default grant in place is caught here too. A trigger function, of a table or of an event, is left out, since no role can call it.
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
        + "WHERE n.nspname = 'content' AND a.grantee = 0 "
        + "UNION ALL SELECT n.nspname || '.' || p.proname || ': EXECUTE' FROM pg_catalog.pg_proc p JOIN pg_catalog.pg_namespace n ON n.oid = p.pronamespace "
        + "WHERE n.nspname IN ('public', 'content') AND p.prosecdef AND p.prorettype NOT IN ('pg_catalog.trigger'::pg_catalog.regtype, 'pg_catalog.event_trigger'::pg_catalog.regtype) "
        + "AND pg_catalog.has_function_privilege('public', p.oid, 'EXECUTE')";

    [DatabaseFact]
    public async Task AfterTheMigrationsPublicHoldsNothingOnTheRelationsTheirColumnsTheContentSchemaOrAFunctionRunAsItsOwner()
    {
        await using var database = await ScratchDatabase.MigratedAsync();

        Assert.Empty(await database.FirstColumnAsOwnerAsync(HeldByPublic));
    }
}
