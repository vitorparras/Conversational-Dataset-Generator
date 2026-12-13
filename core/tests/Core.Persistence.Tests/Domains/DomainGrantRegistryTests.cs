using Core.Persistence.Custody;
using Core.Persistence.Domains;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Notices;
using Core.Persistence.Tests.People;
using Npgsql;

namespace Core.Persistence.Tests.Domains;

/// <summary>
/// The grant of a domain to a person (#1091): the owner grants until a day and revokes, the application reads the domains granted, valid and not revoked, the oldest grant first; a refusal
/// writes nothing; and the table keeps every grant, with who and when from the server, so that renewing adds a row and nothing rewrites the past.
/// </summary>
[Trait("Category", "Database")]
public sealed class DomainGrantRegistryTests(PeopleDatabase database) : IClassFixture<PeopleDatabase>, IAsyncDisposable
{
    private const string Rows = "SELECT count(*) FROM public.domain_grant";

    private NpgsqlDataSource? owner;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task AGrantUntilADayIsReadUntilTheEndOfThatDayWithWhoGrantedFromTheServer()
    {
        var (writing, person, domain) = await SceneAsync();

        var outcome = await writing.GrantAsync(person.Name, domain, GrantsDatabase.Terms(30), Token);

        Assert.Equal(DomainGrantOutcome.Granted, outcome);
        Assert.Equal([GrantsDatabase.Curating(domain)], await (await database.ReadingAsync()).GrantedToAsync(person.Id, Token));
        Assert.Equal(
            $"{GrantsDatabase.Text(GrantsDatabase.Today(30))},owner",
            await database.TextAsync(
                "SELECT concat_ws(',', (expires_at - interval '1 day')::date, CASE WHEN granted_by = current_user THEN 'owner' END) " +
                $"FROM public.domain_grant WHERE person_id = {person.Id}"));
    }

    [DatabaseFact]
    public async Task AGrantUntilTodayIsReadTodaySinceItLastsUntilTheEndOfTheDay()
    {
        var (writing, person, domain) = await SceneAsync();

        var outcome = await writing.GrantAsync(person.Name, domain, GrantsDatabase.Terms(0), Token);

        Assert.Equal(DomainGrantOutcome.Granted, outcome);
        Assert.Equal([GrantsDatabase.Curating(domain)], await (await database.ReadingAsync()).GrantedToAsync(person.Id, Token));
    }

    [DatabaseFact]
    public async Task TheDomainsGrantedAreReadTheOldestGrantFirst()
    {
        var (writing, person, first) = await SceneAsync();
        var second = await GrantsDatabase.NewDomainAsync(owner!);
        _ = await writing.GrantAsync(person.Name, second, GrantsDatabase.Terms(30), Token);
        _ = await writing.GrantAsync(person.Name, first, GrantsDatabase.Terms(30), Token);

        var granted = await (await database.ReadingAsync()).GrantedToAsync(person.Id, Token);

        Assert.Equal([GrantsDatabase.Curating(second), GrantsDatabase.Curating(first)], granted);
    }

    [DatabaseFact]
    public async Task ARevokedGrantIsNoLongerReadAndKeepsWhoRevokedFromTheServer()
    {
        var (writing, person, domain) = await SceneAsync();
        _ = await writing.GrantAsync(person.Name, domain, GrantsDatabase.Terms(30), Token);

        var outcome = await writing.RevokeAsync(person.Name, domain, Token);

        Assert.Equal(DomainGrantOutcome.Revoked, outcome);
        Assert.Empty(await (await database.ReadingAsync()).GrantedToAsync(person.Id, Token));
        Assert.Equal("owner", await database.TextAsync(
            $"SELECT CASE WHEN revoked_by = current_user AND revoked_at IS NOT NULL THEN 'owner' END FROM public.domain_grant WHERE person_id = {person.Id}"));
    }

    [DatabaseFact]
    public async Task AnExpiredGrantIsNotReadAndAGrantAfterItIsANewRow()
    {
        var (writing, person, domain) = await SceneAsync();
        await database.ExpiredGrantAsync(person.Id, domain);
        var expired = await (await database.ReadingAsync()).GrantedToAsync(person.Id, Token);

        var outcome = await writing.GrantAsync(person.Name, domain, GrantsDatabase.Terms(30), Token);

        Assert.Empty(expired);
        Assert.Equal(DomainGrantOutcome.Granted, outcome);
        Assert.Equal("2", await database.TextAsync($"SELECT count(*) FROM public.domain_grant WHERE person_id = {person.Id}"));
    }

    [DatabaseFact]
    public async Task GrantingAgainAfterARevocationAddsARowAndTheRevokedOneStaysAsItWas()
    {
        var (writing, person, domain) = await SceneAsync();
        _ = await writing.GrantAsync(person.Name, domain, GrantsDatabase.Terms(30), Token);
        _ = await writing.RevokeAsync(person.Name, domain, Token);

        var outcome = await writing.GrantAsync(person.Name, domain, GrantsDatabase.Terms(60), Token);

        Assert.Equal(DomainGrantOutcome.Granted, outcome);
        Assert.Equal([GrantsDatabase.Curating(domain)], await (await database.ReadingAsync()).GrantedToAsync(person.Id, Token));
        Assert.Equal("revoked,valid", await database.TextAsync(
            $"SELECT string_agg(CASE WHEN revoked_at IS NULL THEN 'valid' ELSE 'revoked' END, ',' ORDER BY id) FROM public.domain_grant WHERE person_id = {person.Id}"));
    }

    [DatabaseFact]
    public async Task GrantingWhatIsAlreadyValidIsRefusedAndWritesNothing()
    {
        var (writing, person, domain) = await SceneAsync();
        _ = await writing.GrantAsync(person.Name, domain, GrantsDatabase.Terms(30), Token);
        var before = await database.TextAsync(Rows);

        var outcome = await writing.GrantAsync(person.Name, domain, GrantsDatabase.Terms(90), Token);

        Assert.Equal((DomainGrantOutcome.AlreadyGranted, before), (outcome, await database.TextAsync(Rows)));
    }

    [DatabaseFact]
    public async Task APersonOrADomainThatDoesNotExistOrADayPastIsRefusedEachByItsOwnOutcomeAndWritesNothing()
    {
        var (writing, person, domain) = await SceneAsync();
        var before = await database.TextAsync(Rows);

        var refused = (
            await writing.GrantAsync("zqx-pessoa-inexistente", domain, GrantsDatabase.Terms(30), Token),
            await writing.GrantAsync(person.Name, "zqx-dominio-inexistente", GrantsDatabase.Terms(30), Token),
            await writing.GrantAsync(person.Name, domain, GrantsDatabase.Terms(-2), Token));

        Assert.Equal((DomainGrantOutcome.PersonUnknown, DomainGrantOutcome.DomainUnknown, DomainGrantOutcome.DayPast), refused);
        Assert.Equal(before, await database.TextAsync(Rows));
    }

    [DatabaseFact]
    public async Task APersonDeactivatedIsNotGranted()
    {
        var (writing, person, domain) = await SceneAsync();
        _ = PeopleDatabase.Id(await (await database.RegistryAsync()).DeactivateAsync(person.Id, CustodyAuthor.System, Token));

        var outcome = await writing.GrantAsync(person.Name, domain, GrantsDatabase.Terms(30), Token);

        Assert.Equal(DomainGrantOutcome.PersonUnknown, outcome);
    }

    [DatabaseFact]
    public async Task TheGrantOfAPersonDeactivatedIsNoLongerRead()
    {
        var (writing, person, domain) = await SceneAsync();
        _ = await writing.GrantAsync(person.Name, domain, GrantsDatabase.Terms(30), Token);
        _ = PeopleDatabase.Id(await (await database.RegistryAsync()).DeactivateAsync(person.Id, CustodyAuthor.System, Token));

        var granted = await (await database.ReadingAsync()).GrantedToAsync(person.Id, Token);

        Assert.Empty(granted);
    }

    [DatabaseFact]
    public async Task GrantsOfTheSamePairAtOnceWriteOneAndRefuseTheOthers()
    {
        const int Attempts = 8;
        var (writing, person, domain) = await SceneAsync();

        var outcomes = await Task.WhenAll(Enumerable.Range(0, Attempts).Select(_ => writing.GrantAsync(person.Name, domain, GrantsDatabase.Terms(30), Token)));

        Assert.Equal(1, outcomes.Count(outcome => outcome == DomainGrantOutcome.Granted));
        Assert.Equal(Attempts - 1, outcomes.Count(outcome => outcome == DomainGrantOutcome.AlreadyGranted));
        Assert.Equal("1", await database.TextAsync($"SELECT count(*) FROM public.domain_grant WHERE person_id = {person.Id}"));
        Assert.Equal("1", await database.TextAsync(
            $"SELECT count(*) FROM public.custody_event e JOIN public.domain_grant g ON e.item_kind = 'domain_grant' AND e.item_id = g.id WHERE g.person_id = {person.Id}"));
    }

    [DatabaseFact]
    public async Task RevokingWhereNoGrantIsValidIsRefusedAndWritesNothing()
    {
        var (writing, person, domain) = await SceneAsync();
        await database.ExpiredGrantAsync(person.Id, domain);

        var outcome = await writing.RevokeAsync(person.Name, domain, Token);

        Assert.Equal(DomainGrantOutcome.NotGranted, outcome);
        Assert.Equal("0", await database.TextAsync($"SELECT count(*) FROM public.domain_grant WHERE person_id = {person.Id} AND revoked_at IS NOT NULL"));
    }

    [DatabaseFact]
    public async Task TheApplicationOnlyReadsTheGrants()
    {
        var (writing, person, domain) = await SceneAsync();
        _ = await writing.GrantAsync(person.Name, domain, GrantsDatabase.Terms(30), Token);

        var refused = new[]
        {
            await database.RefusedToAppAsync($"INSERT INTO public.domain_grant (person_id, domain_id, expires_at) SELECT {person.Id}, domain_id, expires_at FROM public.domain_grant LIMIT 1"),
            await database.RefusedToAppAsync($"UPDATE public.domain_grant SET revoked_at = now() WHERE person_id = {person.Id}"),
            await database.RefusedToAppAsync($"DELETE FROM public.domain_grant WHERE person_id = {person.Id}"),
        };

        Assert.All(refused, refusal => Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refusal.SqlState));
    }

    [DatabaseFact]
    public async Task TheOwnerNeitherRemovesNorEmptiesNorChangesAGrantNorRevokesItTwice()
    {
        var (writing, person, domain) = await SceneAsync();
        _ = await writing.GrantAsync(person.Name, domain, GrantsDatabase.Terms(30), Token);
        var changed = await database.RefusedToOwnerAsync($"UPDATE public.domain_grant SET expires_at = expires_at + interval '1 year' WHERE person_id = {person.Id}");
        _ = await writing.RevokeAsync(person.Name, domain, Token);

        var refused = new[]
        {
            changed,
            await database.RefusedToOwnerAsync($"UPDATE public.domain_grant SET revoked_at = now() WHERE person_id = {person.Id}"),
            await database.RefusedToOwnerAsync($"DELETE FROM public.domain_grant WHERE person_id = {person.Id}"),
            await database.RefusedToOwnerAsync("TRUNCATE public.domain_grant"),
        };

        Assert.All(refused, refusal => Assert.Equal(PostgresErrorCodes.RestrictViolation, refusal.SqlState));
    }

    [DatabaseFact]
    public async Task AGrantThatEndsBeforeItIsMadeIsRefusedByTheTable()
    {
        var (_, person, domain) = await SceneAsync();

        var refusal = await database.RefusedToOwnerAsync(
            $"INSERT INTO public.domain_grant (person_id, domain_id, expires_at, purpose, term_reference, function_name) SELECT {person.Id}, id, now() - interval '1 second', "
            + $"'{GrantsDatabase.Purpose}', '{GrantsDatabase.Term}', 'Curadoria do acervo' FROM public.domain WHERE name = '{domain}'");

        Assert.Equal(("domain_grant_expires_after_granted", PostgresErrorCodes.CheckViolation), (refusal.ConstraintName, refusal.SqlState));
    }

    public async ValueTask DisposeAsync()
    {
        if (owner is not null)
        {
            await owner.DisposeAsync();
        }
    }

    private async Task<(DomainGrantRegistry Writing, (long Id, string Name) Person, string Domain)> SceneAsync()
    {
        owner ??= await database.OwnerAsync();
        return (new DomainGrantRegistry(owner), await database.NewCuratorAsync(), await GrantsDatabase.NewDomainAsync(owner));
    }
}
