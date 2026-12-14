using System.Globalization;
using Core.Persistence.Custody;
using Core.Persistence.Domains;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Notices;
using Core.Persistence.Tests.People;
using Npgsql;

namespace Core.Persistence.Tests.Domains;

/// <summary>
/// A grant carries the function the person holds in its domain, one of the four that work in a domain: the table refuses a grant written from now on without it, a function
/// without domain, a grant to a person of the administration or of the audit, and a change of it; a grant from before keeps the function of the registry until its term.
/// </summary>
[Trait("Category", "Database")]
public sealed class DomainGrantFunctionTests(PeopleDatabase database) : IClassFixture<PeopleDatabase>, IAsyncDisposable
{
    private const string Zone = "America/Sao_Paulo";

    private NpgsqlDataSource? owner;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task GrantWithoutFunctionIsRefusedFromNowOn()
    {
        var (_, person, domain) = await SceneAsync();

        var refusal = await database.RefusedToOwnerAsync(Insert(person.Id, domain, "NULL"));

        Assert.Equal((PostgresErrorCodes.CheckViolation, "domain_grant_function_required"), (refusal.SqlState, refusal.ConstraintName));
    }

    [DatabaseTheory]
    [InlineData("Administração técnica")]
    [InlineData("Auditoria")]
    [InlineData("zqx-funcao")]
    public async Task GrantOfAFunctionWithoutDomainIsRefused(string function)
    {
        var (_, person, domain) = await SceneAsync();

        var refusal = await database.RefusedToOwnerAsync(Insert(person.Id, domain, $"'{function}'"));

        Assert.Equal((PostgresErrorCodes.CheckViolation, "domain_grant_function_with_domain"), (refusal.SqlState, refusal.ConstraintName));
    }

    [DatabaseTheory]
    [InlineData("Administração técnica")]
    [InlineData("Auditoria")]
    public async Task GrantToAnAdministratorIsRefusedByTheDatabase(string function)
    {
        var (writing, _, domain) = await SceneAsync();
        var person = await NewPersonAsync(function);
        var rows = $"SELECT count(*) FROM public.domain_grant WHERE person_id = {person.Id}";

        var refusal = await database.RefusedToOwnerAsync(Insert(person.Id, domain, $"'{PersonFunctions.Curation}'"));
        var outcome = await writing.GrantAsync(person.Name, domain, GrantsDatabase.Terms(30), Token);

        Assert.Equal((PostgresErrorCodes.CheckViolation, "a person of a function without domain gets no grant"), (refusal.SqlState, refusal.MessageText));
        Assert.Equal((DomainGrantOutcome.FunctionWithoutDomain, "0"), (outcome, await database.TextAsync(rows)));
    }

    [DatabaseFact]
    public async Task GrantFunctionCannotBeChanged()
    {
        var (writing, person, domain) = await SceneAsync();
        _ = await writing.GrantAsync(person.Name, domain, GrantsDatabase.Terms(30), Token);

        var refusal = await RefusedChangeAsync("Anotação", person.Id);

        Assert.Equal(PostgresErrorCodes.RestrictViolation, refusal.SqlState);
        Assert.Equal([GrantsDatabase.Curating(domain)], await (await database.ReadingAsync()).GrantedToAsync(person.Id, Token));
    }

    [DatabaseFact]
    public async Task GrantFunctionTakenAwayByAChangeIsRefusedAsMissing()
    {
        var (writing, person, domain) = await SceneAsync();
        _ = await writing.GrantAsync(person.Name, domain, GrantsDatabase.Terms(30), Token);

        var refusal = await RefusedChangeAsync(DBNull.Value, person.Id);

        Assert.Equal((PostgresErrorCodes.CheckViolation, "domain_grant_function_required"), (refusal.SqlState, refusal.ConstraintName));
    }

    [DatabaseFact]
    public async Task GrantFunctionIsReadAndNotTheOneOfTheRegistry()
    {
        var (writing, person, domain) = await SceneAsync();

        _ = await writing.GrantAsync(person.Name, domain, GrantsDatabase.Terms(30) with { Function = "Anotação" }, Token);

        Assert.Equal([new GrantedDomain(domain, "Anotação")], await (await database.ReadingAsync()).GrantedToAsync(person.Id, Token));
    }

    [DatabaseFact]
    public async Task OldGrantKeepsTheFunctionOfTheRegistry()
    {
        var (_, person, domain) = await SceneAsync();
        await using var insert = owner!.CreateCommand(
            "INSERT INTO public.domain_grant (person_id, domain_id, granted_at, expires_at) "
            + "SELECT @person, id, '2026-12-01T00:00:00Z', now() + interval '30 days' FROM public.domain WHERE name = @domain");
        _ = insert.Parameters.AddWithValue("person", person.Id);
        _ = insert.Parameters.AddWithValue("domain", domain);
        _ = await insert.ExecuteNonQueryAsync(Token);

        _ = PeopleDatabase.Id(await (await database.RegistryAsync()).ChangeFunctionAsync(person.Id, "Avaliação", CustodyAuthor.System, Token));

        Assert.Equal([new GrantedDomain(domain, "Avaliação")], await (await database.ReadingAsync()).GrantedToAsync(person.Id, Token));
    }

    [DatabaseFact]
    public async Task OldGrantAnswersTheFunctionInItsDomainByTheRegistry()
    {
        var (_, person, domain) = await SceneAsync();
        await using var insert = owner!.CreateCommand(
            "INSERT INTO public.domain_grant (person_id, domain_id, granted_at, expires_at) "
            + "SELECT @person, id, '2026-12-01T00:00:00Z', now() + interval '30 days' FROM public.domain WHERE name = @domain RETURNING domain_id");
        _ = insert.Parameters.AddWithValue("person", person.Id);
        _ = insert.Parameters.AddWithValue("domain", domain);
        var domainId = (int)(await insert.ExecuteScalarAsync(Token))!;

        Assert.Equal(PersonFunctions.Curation, await FunctionInAsync(person.Id, domainId));
    }

    [DatabaseTheory]
    [InlineData("Administração técnica")]
    [InlineData("Auditoria")]
    public async Task GrantInForceAnswersNoFunctionOnceTheRegistryMovedToAFunctionWithoutDomain(string function)
    {
        var (writing, person, domain) = await SceneAsync();
        _ = await writing.GrantAsync(person.Name, domain, GrantsDatabase.Terms(30), Token);
        var domainId = int.Parse(await database.TextAsync($"SELECT id FROM public.domain WHERE name = '{domain}'"), CultureInfo.InvariantCulture);
        var before = await FunctionInAsync(person.Id, domainId);

        _ = PeopleDatabase.Id(await (await database.RegistryAsync()).ChangeFunctionAsync(person.Id, function, CustodyAuthor.System, Token));

        Assert.Equal(PersonFunctions.Curation, before);
        Assert.Null(await FunctionInAsync(person.Id, domainId));
        Assert.Equal("1", await database.TextAsync($"SELECT count(*) FROM public.domain_grant WHERE person_id = {person.Id} AND revoked_at IS NULL AND expires_at > now()"));
    }

    [DatabaseFact]
    public async Task GrantEndsAtTheEndOfTheDayInUtcWhateverTheZoneOfTheSession()
    {
        var (_, person, domain) = await SceneAsync();
        var builder = new NpgsqlConnectionStringBuilder((await database.ScratchAsync()).OwnerConnectionString) { Timezone = Zone };
        await using var zoned = NpgsqlDataSource.Create(builder.ConnectionString);

        _ = await new DomainGrantRegistry(zoned).GrantAsync(person.Name, domain, GrantsDatabase.Terms(30), Token);

        Assert.Equal(
            $"{GrantsDatabase.Text(GrantsDatabase.Today(31))} 00:00,21:00",
            await database.TextAsync(
                $"SELECT concat_ws(',', to_char(expires_at AT TIME ZONE 'UTC', 'YYYY-MM-DD HH24:MI'), to_char(expires_at AT TIME ZONE '{Zone}', 'HH24:MI')) "
                + $"FROM public.domain_grant WHERE person_id = {person.Id}"));
    }

    public async ValueTask DisposeAsync()
    {
        if (owner is not null)
        {
            await owner.DisposeAsync();
        }
    }

    private async Task<object?> FunctionInAsync(long personId, int domainId)
    {
        await using var asked = owner!.CreateCommand(DomainGrantStatements.FunctionIn);
        _ = asked.Parameters.AddWithValue("person", personId);
        _ = asked.Parameters.AddWithValue("domain", domainId);
        _ = asked.Parameters.AddWithValue("administration", PersonFunctions.Administration);
        _ = asked.Parameters.AddWithValue("audit", PersonFunctions.Audit);
        return await asked.ExecuteScalarAsync(Token);
    }

    private async Task<PostgresException> RefusedChangeAsync(object function, long personId)
    {
        await using var change = owner!.CreateCommand("UPDATE public.domain_grant SET function_name = @function WHERE person_id = @person");
        _ = change.Parameters.AddWithValue("function", function);
        _ = change.Parameters.AddWithValue("person", personId);
        return await Assert.ThrowsAsync<PostgresException>(() => change.ExecuteNonQueryAsync(Token));
    }

    private static string Insert(long personId, string domain, string function) =>
        "INSERT INTO public.domain_grant (person_id, domain_id, expires_at, purpose, term_reference, function_name) "
        + $"SELECT {personId}, id, now() + interval '30 days', '{GrantsDatabase.Purpose}', '{GrantsDatabase.Term}', {function} FROM public.domain WHERE name = '{domain}'";

    private async Task<(long Id, string Name)> NewPersonAsync(string function)
    {
        var name = PeopleDatabase.NewName();
        var registry = await database.RegistryAsync();
        return (PeopleDatabase.Id(await registry.CreateAsync(new NewPerson(name, function), CustodyAuthor.System, Token)), name);
    }

    private async Task<(DomainGrantRegistry Writing, (long Id, string Name) Person, string Domain)> SceneAsync()
    {
        owner ??= await database.OwnerAsync();
        return (new DomainGrantRegistry(owner), await database.NewCuratorAsync(), await GrantsDatabase.NewDomainAsync(owner));
    }
}
