using System.Globalization;
using Core.Persistence.Custody;
using Core.Persistence.People;
using Core.Persistence.Tests.Domains;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Notices;
using Core.Persistence.Tests.People;
using Npgsql;

namespace Core.Persistence.Tests.Custody;

/// <summary>
/// The custodians (operacao/002 and 010): the guard of the key and the owner credential of the database each point to a person of the registry, declared with the owner credential.
/// A new holder ends the previous one without erasing it, one person never holds both at once, the holder is an active person, each declaration is an event of the chain without
/// a name, and the application's role declares nothing.
/// </summary>
[Trait("Category", "Database")]
public sealed class CustodianRegistryTests(PeopleDatabase database) : IClassFixture<PeopleDatabase>, IAsyncDisposable
{
    private NpgsqlDataSource? owner;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task SamePersonCannotHoldTheKeyAndTheDatabase()
    {
        var registry = await WritingAsync();
        var (person, _) = await database.NewCuratorAsync();
        _ = await registry.DeclareAsync(CustodianRole.Key, person, Token);

        var refused = await registry.DeclareAsync(CustodianRole.Database, person, Token);
        var byTheTable = await database.RefusedToOwnerAsync($"INSERT INTO public.custodian (role, person_id) VALUES ('database', {person})");

        Assert.Equal(CustodianOutcome.HoldsTheOtherRole, refused);
        Assert.Equal("key", await database.TextAsync($"SELECT string_agg(role, ',') FROM public.custodian WHERE person_id = {person}"));
        Assert.Equal((PostgresErrorCodes.UniqueViolation, "custodian_one_role_per_person"), (byTheTable.SqlState, byTheTable.ConstraintName));
    }

    [DatabaseFact]
    public async Task NewHolderEndsThePreviousWithoutErasing()
    {
        var registry = await WritingAsync();
        var (previous, _) = await database.NewCuratorAsync();
        var (next, nextName) = await database.NewCuratorAsync();
        var (other, _) = await database.NewCuratorAsync();
        _ = await registry.DeclareAsync(CustodianRole.Key, previous, Token);

        var declared = await registry.DeclareAsync(CustodianRole.Key, next, Token);
        var secondInForce = await database.RefusedToOwnerAsync($"INSERT INTO public.custodian (role, person_id) VALUES ('key', {other})");

        Assert.Equal(CustodianOutcome.Declared, declared);
        Assert.Equal([(CustodianRole.Key, nextName)], (await registry.InForceAsync(Token)).Select(holder => (holder.Role, holder.Name)));
        Assert.Equal((PostgresErrorCodes.UniqueViolation, "custodian_one_in_force_per_role"), (secondInForce.SqlState, secondInForce.ConstraintName));
        Assert.Equal("ended", await database.TextAsync($"SELECT string_agg(CASE WHEN ended_at IS NULL THEN 'in force' ELSE 'ended' END, ',') FROM public.custodian WHERE person_id = {previous}"));
        Assert.Equal(
            $"{next}",
            await database.TextAsync("SELECT string_agg(person_id::text, ',') FROM public.custodian WHERE role = 'key' AND ended_at IS NULL"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, (await database.RefusedToOwnerAsync($"DELETE FROM public.custodian WHERE person_id = {previous}")).SqlState);
        Assert.Equal(PostgresErrorCodes.RestrictViolation, (await database.RefusedToOwnerAsync($"UPDATE public.custodian SET ended_at = NULL WHERE person_id = {previous}")).SqlState);
    }

    [DatabaseFact]
    public async Task HolderMustBeAnActivePerson()
    {
        var registry = await WritingAsync();
        var (inactive, _) = await database.NewCuratorAsync();
        Assert.Equal(PersonOutcome.Done, (await (await database.RegistryAsync()).DeactivateAsync(inactive, CustodyAuthor.System, Token)).Outcome);
        var unknown = long.Parse(await database.TextAsync("SELECT max(id) + 1000 FROM public.person"), CultureInfo.InvariantCulture);
        var before = await database.TextAsync("SELECT count(*) FROM public.custodian");

        CustodianOutcome[] refused =
        [
            await registry.DeclareAsync(CustodianRole.Database, inactive, Token),
            await registry.DeclareAsync(CustodianRole.Key, unknown, Token),
        ];

        Assert.Equal([CustodianOutcome.PersonUnknown, CustodianOutcome.PersonUnknown], refused);
        Assert.Equal(before, await database.TextAsync("SELECT count(*) FROM public.custodian"));
    }

    [DatabaseFact]
    public async Task DeclarationGoesToTheChainWithoutAName()
    {
        var registry = await WritingAsync();
        var (person, name) = await database.NewCuratorAsync();

        _ = await registry.DeclareAsync(CustodianRole.Database, person, Token);

        Assert.Equal(
            "system,custodian_declared,administrative_act,database",
            await database.TextAsync(
                "SELECT string_agg(concat_ws(',', CASE WHEN e.actor_system THEN 'system' END, e.step, e.reason, e.reference), ';' ORDER BY e.sequence) " +
                $"FROM public.custody_event e JOIN public.custodian c ON e.item_kind = 'custodian' AND e.item_id = c.id WHERE c.person_id = {person}"));
        Assert.Equal("0", await database.TextAsync($"SELECT count(*) FROM public.custody_event e WHERE strpos(e::text, '{name}') > 0"));
    }

    [DatabaseFact]
    public async Task ApplicationRoleCannotDeclareAHolder()
    {
        var (person, _) = await database.NewCuratorAsync();
        var application = new CustodianRegistry(await database.ApplicationAsync());

        PostgresException[] refused =
        [
            await database.RefusedToAppAsync($"INSERT INTO public.custodian (role, person_id) VALUES ('key', {person})"),
            await database.RefusedToAppAsync("UPDATE public.custodian SET ended_at = now()"),
        ];

        Assert.All(refused, refusal => Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refusal.SqlState));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, (await Assert.ThrowsAsync<PostgresException>(() => application.DeclareAsync(CustodianRole.Key, person, Token))).SqlState);
    }

    public async ValueTask DisposeAsync()
    {
        if (owner is not null)
        {
            await owner.DisposeAsync();
        }
    }

    private async Task<CustodianRegistry> WritingAsync()
    {
        owner ??= await database.OwnerAsync();
        return new CustodianRegistry(owner);
    }
}
