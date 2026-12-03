using Core.Persistence.Migrations;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Migrations;

/// <summary>The migrated database the other tests start from, a copy of a model migrated once: it is what a migration from nothing writes, and each copy is apart.</summary>
[Trait("Category", "Database")]
public sealed class MigratedCopyTests
{
    private const string Relations =
        "SELECT n.nspname || '.' || c.relname || ':' || c.relkind || ':' || pg_catalog.pg_get_userbyid(c.relowner) || ':' || coalesce(c.relacl::text, '') "
        + "FROM pg_catalog.pg_class c JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname NOT IN ('pg_catalog', 'information_schema', 'pg_toast') ORDER BY 1";

    private const string Extensions = "SELECT extname || ':' || extversion FROM pg_catalog.pg_extension ORDER BY 1";

    private const string TheDatabase =
        "SELECT pg_catalog.pg_get_userbyid(datdba) || ':' || coalesce(datacl::text, '') || ':' || datallowconn FROM pg_catalog.pg_database WHERE datname = pg_catalog.current_database()";

    [DatabaseFact]
    public async Task TheCopyHoldsWhatAMigrationFromNothingWritesAndTheRunnerFindsNothingToApplyOverIt()
    {
        await using var fromNothing = await ScratchDatabase.CreateAsync();
        _ = await fromNothing.MigrateAsync(EmbeddedMigrations.Load());
        await using var copy = await ScratchDatabase.MigratedAsync();

        Assert.Equal(await ShapeAsync(fromNothing), await ShapeAsync(copy));
        Assert.Equal(MigrationOutcome.NothingToDo, (await copy.MigrateAsync(EmbeddedMigrations.Load())).Outcome);
    }

    [DatabaseFact]
    public async Task WhatOneCopyWritesIsNotInAnother()
    {
        await using var one = await ScratchDatabase.MigratedAsync();
        await using var other = await ScratchDatabase.MigratedAsync();

        await one.RunAsOwnerAsync("CREATE TABLE public.zqx_only_here (a integer)");

        Assert.Equal((true, false), (await one.TableExistsAsync("zqx_only_here"), await other.TableExistsAsync("zqx_only_here")));
    }

    private static async Task<IReadOnlyList<string>> ShapeAsync(ScratchDatabase database) =>
    [
        .. await database.FirstColumnAsOwnerAsync(Relations),
        .. await database.FirstColumnAsOwnerAsync(Extensions),
        .. await database.FirstColumnAsOwnerAsync(TheDatabase),
        .. (await database.ReadRegistryAsync()).Select(row => $"{row.Version}:{row.Name}:{row.Sha256}:{row.AppliedBy}"),
    ];
}
