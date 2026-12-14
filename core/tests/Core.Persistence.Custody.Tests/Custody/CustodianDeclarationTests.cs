using System.Globalization;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Verification;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Custody;

/// <summary>
/// The declaration of the custodians over the registry of the module: each guard is written and read back under its own name, one declaration writes one holder and one event,
/// a person who holds one guard is refused the other, by the registry and by the table, an inactive or unknown person is refused as unknown, and while the chain is broken the chain refuses the declaration.
/// </summary>
[Trait("Category", "Database")]
public sealed class CustodianDeclarationTests
{
    private const string Breaking = "ALTER TABLE public.custody_event DISABLE TRIGGER custody_event_never_changed; UPDATE public.custody_event SET item_id = item_id + 1 WHERE sequence = (SELECT min(sequence) FROM public.custody_event); "
        + "ALTER TABLE public.custody_event ENABLE ALWAYS TRIGGER custody_event_never_changed";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task EachGuardIsWrittenAndReadUnderItsOwnName()
    {
        await using var database = await WorldAsync();
        await using var owner = NpgsqlDataSource.Create(database.OwnerConnectionString);
        await using var application = NpgsqlDataSource.Create(database.AppConnectionString);
        var registry = new CustodianRegistry(owner);

        CustodianOutcome[] declared = [await registry.DeclareAsync(CustodianRole.Key, await IdOfAsync(database, "zqx-holder-a"), Token),
            await registry.DeclareAsync(CustodianRole.Database, await IdOfAsync(database, "zqx-holder-b"), Token)];

        Assert.Equal([CustodianOutcome.Declared, CustodianOutcome.Declared], declared);
        Assert.Equal(
            [(CustodianRole.Key, "zqx-holder-a"), (CustodianRole.Database, "zqx-holder-b")],
            (await new CustodianRegistry(application).InForceAsync(Token)).Select(holder => (holder.Role, holder.Name)));
        Assert.Equal(
            ["database:zqx-holder-b", "key:zqx-holder-a"],
            await database.FirstColumnAsOwnerAsync("SELECT c.role || ':' || p.name FROM public.custodian c JOIN public.person p ON p.id = c.person_id ORDER BY c.role"));
    }

    [DatabaseFact]
    public async Task OneDeclarationWritesOneHolderAndOneEvent()
    {
        await using var database = await WorldAsync();
        await using var owner = NpgsqlDataSource.Create(database.OwnerConnectionString);

        _ = await new CustodianRegistry(owner).DeclareAsync(CustodianRole.Key, await IdOfAsync(database, "zqx-holder-a"), Token);

        Assert.Equal(
            ["1|1"],
            await database.FirstColumnAsOwnerAsync(
                "SELECT (SELECT count(*) FROM public.custodian) || '|' || (SELECT count(*) FROM public.custody_event WHERE step = 'custodian_declared')"));
    }

    [DatabaseFact]
    public async Task HolderOfOneGuardIsRefusedTheOther()
    {
        await using var database = await WorldAsync();
        await using var owner = NpgsqlDataSource.Create(database.OwnerConnectionString);
        var registry = new CustodianRegistry(owner);
        var holder = await IdOfAsync(database, "zqx-holder-a");
        _ = await registry.DeclareAsync(CustodianRole.Key, holder, Token);

        var refused = await registry.DeclareAsync(CustodianRole.Database, holder, Token);
        var byTheTable = await Assert.ThrowsAsync<PostgresException>(() => database.RunAsOwnerAsync($"INSERT INTO public.custodian (role, person_id) VALUES ('database', {holder})"));

        Assert.Equal(CustodianOutcome.HoldsTheOtherRole, refused);
        Assert.Equal(["key"], await database.FirstColumnAsOwnerAsync($"SELECT role FROM public.custodian WHERE person_id = {holder}"));
        Assert.Equal((PostgresErrorCodes.UniqueViolation, "custodian_one_role_per_person"), (byTheTable.SqlState, byTheTable.ConstraintName));
    }

    [DatabaseFact]
    public async Task InactiveOrUnknownPersonIsRefusedAsUnknown()
    {
        await using var database = await WorldAsync();
        await using var owner = NpgsqlDataSource.Create(database.OwnerConnectionString);
        var registry = new CustodianRegistry(owner);

        CustodianOutcome[] refused = [await registry.DeclareAsync(CustodianRole.Key, await IdOfAsync(database, "zqx-inactive"), Token),
            await registry.DeclareAsync(CustodianRole.Database, 999_999, Token)];

        Assert.Equal([CustodianOutcome.PersonUnknown, CustodianOutcome.PersonUnknown], refused);
        Assert.Equal(["0"], await database.FirstColumnAsOwnerAsync("SELECT count(*)::text FROM public.custodian"));
    }

    [DatabaseFact]
    public async Task DeclarationWhileTheChainIsBrokenIsRefusedByTheChain()
    {
        await using var database = await WorldAsync();
        await using var owner = NpgsqlDataSource.Create(database.OwnerConnectionString);
        await using var application = NpgsqlDataSource.Create(database.AppConnectionString);
        var registry = new CustodianRegistry(owner);
        _ = await registry.DeclareAsync(CustodianRole.Key, await IdOfAsync(database, "zqx-holder-a"), Token);
        await database.ExecuteAsSuperuserAsync(Breaking);
        Assert.False((await new CustodyVerifier(application, TimeProvider.System).VerifyAsync(Token)).Passed);

        var refused = await registry.DeclareAsync(CustodianRole.Database, await IdOfAsync(database, "zqx-holder-b"), Token);

        Assert.Equal(CustodianOutcome.ChainRefused, refused);
        Assert.Equal(["key"], await database.FirstColumnAsOwnerAsync("SELECT role FROM public.custodian"));
    }

    private static async Task<long> IdOfAsync(ScratchDatabase database, string name) =>
        long.Parse(Assert.Single(await database.FirstColumnAsOwnerAsync($"SELECT id::text FROM public.person WHERE name = '{name}'")), CultureInfo.InvariantCulture);

    private static async Task<ScratchDatabase> WorldAsync()
    {
        var database = await ScratchDatabase.MigratedAsync();
        await database.RunAsOwnerAsync(
            "INSERT INTO public.person (name, function_name, active) VALUES ('zqx-holder-a', 'Anotação', true), ('zqx-holder-b', 'Anotação', true), ('zqx-inactive', 'Anotação', false)");
        return database;
    }
}
