using Core.Persistence.Migrations;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Migrations;

/// <summary>The migrated database the other tests start from, a copy of a model migrated once: it is what a migration from nothing writes, and each copy is apart.</summary>
[Trait("Category", "Database")]
public sealed class MigratedCopyTests
{
    private const string Relations =
        "SELECT n.nspname || '.' || c.relname || ':' || c.relkind::text || ':' || pg_catalog.pg_get_userbyid(c.relowner) || ':' || coalesce(c.relacl::text, '') "
        + "FROM pg_catalog.pg_class c JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname NOT IN ('pg_catalog', 'information_schema', 'pg_toast') ORDER BY 1";

    private const string Extensions = "SELECT extname || ':' || extversion FROM pg_catalog.pg_extension ORDER BY 1";

    private const string TheDatabase =
        "SELECT pg_catalog.pg_get_userbyid(datdba) || ':' || coalesce(datacl::text, '') || ':' || datallowconn FROM pg_catalog.pg_database WHERE datname = pg_catalog.current_database()";

    // The settings kept per database are not what a copy takes from its model, so a migration that wrote one would leave it out of every copy.
    private const string Settings =
        "SELECT coalesce(r.rolname, '') || ':' || array_to_string(s.setconfig, ',') FROM pg_catalog.pg_db_role_setting s LEFT JOIN pg_catalog.pg_roles r ON r.oid = s.setrole "
        + "WHERE s.setdatabase = (SELECT oid FROM pg_catalog.pg_database WHERE datname = pg_catalog.current_database()) ORDER BY 1";

    [DatabaseFact]
    public async Task TheCopyHoldsWhatAMigrationFromNothingWritesAndTheRunnerFindsNothingToApplyOverIt()
    {
        await using var fromNothing = await ScratchDatabase.CreateAsync();
        _ = await fromNothing.MigrateAsync(EmbeddedMigrations.Load());
        await using var model = await ScratchDatabase.ModelAsync();
        await using var copy = await model.CopyAsync();

        Assert.Equal(await ShapeAsync(fromNothing), await ShapeAsync(copy));
        Assert.Equal(MigrationOutcome.NothingToDo, (await copy.MigrateAsync(EmbeddedMigrations.Load())).Outcome);
    }

    [DatabaseFact]
    public async Task WhatOneCopyWritesIsNotInAnother()
    {
        await using var model = await ScratchDatabase.ModelAsync();
        await using var one = await model.CopyAsync();
        await using var other = await model.CopyAsync();

        await one.RunAsOwnerAsync("CREATE TABLE public.zqx_only_here (a integer)");

        Assert.Equal((true, false), (await one.TableExistsAsync("zqx_only_here"), await other.TableExistsAsync("zqx_only_here")));
    }

    private static async Task<IReadOnlyList<string>> ShapeAsync(ScratchDatabase database) =>
    [
        .. await database.FirstColumnAsOwnerAsync(Relations),
        .. await database.FirstColumnAsOwnerAsync(Extensions),
        .. await database.FirstColumnAsOwnerAsync(TheDatabase),
        .. await database.FirstColumnAsOwnerAsync(Settings),
        .. (await database.ReadRegistryAsync()).Select(row => $"{row.Version}:{row.Name}:{row.Sha256}:{row.AppliedBy}"),
    ];
}
