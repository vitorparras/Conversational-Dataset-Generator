using System.Globalization;
using Core.Persistence.Domains;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Notices;
using Core.Persistence.Tests.People;
using Npgsql;

namespace Core.Persistence.Tests.Domains;

/// <summary>
/// The grant through the screen (#601, #112 CA-3, #113 CA-4): the curation grants, renews and revokes as a person, with the application's role, and the row and the chain keep who did it;
/// no one grants to themselves, not even by writing the table; a renewal is a new row and the revocation of the old in one transaction; two grants of the same pair at once keep one; and
/// the application changes nothing of a grant but its revocation.
/// </summary>
[Trait("Category", "Database")]
public sealed class DomainGrantByPersonTests(PeopleDatabase database) : IClassFixture<PeopleDatabase>, IAsyncDisposable
{
    private NpgsqlDataSource? owner;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task GrantToSelfIsRefusedByTheDatabase()
    {
        var (screen, curator, _, domain) = await SceneAsync();

        var refusal = await database.RefusedToOwnerAsync(
            "INSERT INTO public.domain_grant (person_id, domain_id, expires_at, purpose, term_reference, function_name, granted_by_person) " +
            $"SELECT {curator.Id}, id, now() + interval '30 days', '{GrantsDatabase.Purpose}', '{GrantsDatabase.Term}', 'Anotação', {curator.Id} FROM public.domain WHERE name = '{domain}'");
        var bySelf = await screen.GrantAsync(curator.Id, curator.Name, domain, GrantsDatabase.Terms(30), Token);

        Assert.Equal((PostgresErrorCodes.CheckViolation, "domain_grant_never_to_self"), (refusal.SqlState, refusal.ConstraintName));
        Assert.Equal(DomainGrantOutcome.ToSelf, bySelf);
        Assert.Equal("0", await database.TextAsync($"SELECT count(*) FROM public.domain_grant WHERE person_id = {curator.Id}"));
    }

    [DatabaseFact]
    public async Task NoOneRevokesOrRenewsTheirOwnGrant()
    {
        var (screen, curator, person, domain) = await SceneAsync();
        _ = await screen.GrantAsync(person.Id, curator.Name, domain, GrantsDatabase.Terms(30), Token);

        var revoked = await screen.RevokeAsync(curator.Id, await GrantOfAsync(curator.Id), curator.Name, domain, Token);
        var renewed = await screen.RenewAsync(curator.Id, curator.Name, domain, GrantsDatabase.Today(60), Token);
        var refusal = await database.RefusedToOwnerAsync($"UPDATE public.domain_grant SET revoked_by_person = person_id, revoked_at = now() WHERE person_id = {curator.Id}");

        Assert.Equal((DomainGrantOutcome.ToSelf, DomainGrantOutcome.ToSelf), (revoked, renewed));
        Assert.Equal((PostgresErrorCodes.CheckViolation, "domain_grant_never_to_self"), (refusal.SqlState, refusal.ConstraintName));
        Assert.Equal("1,0", await database.TextAsync($"SELECT concat_ws(',', count(*), count(revoked_at)) FROM public.domain_grant WHERE person_id = {curator.Id}"));
    }

    [DatabaseFact]
    public async Task GrantKeepsWhoGrantedAsAPerson()
    {
        var (screen, curator, person, domain) = await SceneAsync();

        var granted = await screen.GrantAsync(curator.Id, person.Name, domain, GrantsDatabase.Terms(30), Token);

        Assert.Equal(DomainGrantOutcome.Granted, granted);
        Assert.Equal($"{curator.Id}", await database.TextAsync($"SELECT granted_by_person FROM public.domain_grant WHERE person_id = {person.Id}"));
        Assert.Equal($"{curator.Id},domain_granted", await database.TextAsync(EventsOf(person.Id)));
    }

    [DatabaseFact]
    public async Task RevocationKeepsWhoRevokedAsAPerson()
    {
        var (screen, curator, person, domain) = await SceneAsync();
        _ = await screen.GrantAsync(curator.Id, person.Name, domain, GrantsDatabase.Terms(30), Token);
        var revoker = await database.NewCuratorAsync();

        var revoked = await screen.RevokeAsync(revoker.Id, await GrantOfAsync(person.Id), person.Name, domain, Token);

        Assert.Equal(DomainGrantOutcome.Revoked, revoked);
        Assert.Equal(
            $"{revoker.Id},true",
            await database.TextAsync($"SELECT concat_ws(',', revoked_by_person, (revoked_at IS NOT NULL)::text) FROM public.domain_grant WHERE person_id = {person.Id}"));
        Assert.Equal($"{curator.Id},domain_granted;{revoker.Id},domain_grant_revoked", await database.TextAsync(EventsOf(person.Id)));
    }

    [DatabaseFact]
    public async Task RenewalRevokesAndGrantsInOneTransaction()
    {
        var (screen, curator, person, domain) = await SceneAsync();
        _ = await screen.GrantAsync(curator.Id, person.Name, domain, GrantsDatabase.Terms(30), Token);

        var renewed = await screen.RenewAsync(curator.Id, person.Name, domain, GrantsDatabase.Today(60), Token);

        Assert.Equal(DomainGrantOutcome.Renewed, renewed);
        Assert.Equal(
            $"{curator.Id},{GrantsDatabase.Text(GrantsDatabase.Today(30))},{curator.Id},{GrantsDatabase.Purpose},{GrantsDatabase.Term},Curadoria do acervo,true;"
            + $"{curator.Id},{GrantsDatabase.Text(GrantsDatabase.Today(60))},,{GrantsDatabase.Purpose},{GrantsDatabase.Term},Curadoria do acervo,false",
            await database.TextAsync(
                "SELECT string_agg(concat_ws(',', g.granted_by_person, (g.expires_at - interval '1 day')::date, COALESCE(g.revoked_by_person::text, ''), g.purpose, g.term_reference, g.function_name, " +
                "(g.revoked_at IS NOT NULL AND EXISTS (SELECT 1 FROM public.domain_grant n WHERE n.person_id = g.person_id AND n.granted_at = g.revoked_at))::text), ';' ORDER BY g.id) " +
                $"FROM public.domain_grant g WHERE g.person_id = {person.Id}"));
        Assert.Equal($"{curator.Id},domain_granted;{curator.Id},domain_grant_revoked;{curator.Id},domain_granted", await database.TextAsync(EventsOf(person.Id)));
        Assert.Null((await screen.InForceAsync(person.Id, Token)).SinceLastCut);
    }

    [DatabaseFact]
    public async Task RevocationOfAGrantRenewedMeanwhileLeavesTheNewGrantInForce()
    {
        var (screen, curator, person, domain) = await SceneAsync();
        _ = await screen.GrantAsync(curator.Id, person.Name, domain, GrantsDatabase.Terms(30), Token);
        var seen = await GrantOfAsync(person.Id);
        _ = await screen.RenewAsync(curator.Id, person.Name, domain, GrantsDatabase.Today(60), Token);

        var revoked = await screen.RevokeAsync(curator.Id, seen, person.Name, domain, Token);

        Assert.Equal(DomainGrantOutcome.NotGranted, revoked);
        Assert.Equal(
            $"{GrantsDatabase.Text(GrantsDatabase.Today(60))}",
            await database.TextAsync($"SELECT (expires_at - interval '1 day')::date::text FROM public.domain_grant WHERE person_id = {person.Id} AND revoked_at IS NULL"));
    }

    [DatabaseFact]
    public async Task TwoGrantsAtOnceKeepOne()
    {
        var (screen, curator, person, domain) = await SceneAsync();

        var outcomes = await Task.WhenAll(
            screen.GrantAsync(curator.Id, person.Name, domain, GrantsDatabase.Terms(30), Token),
            screen.GrantAsync(curator.Id, person.Name, domain, GrantsDatabase.Terms(40), Token));

        Assert.Equal(new[] { DomainGrantOutcome.Granted, DomainGrantOutcome.AlreadyGranted }, outcomes.Order());
        Assert.Equal("1", await database.TextAsync($"SELECT count(*) FROM public.domain_grant WHERE person_id = {person.Id}"));
    }

    [DatabaseFact]
    public async Task ApplicationRoleChangesNothingButTheRevocation()
    {
        var (screen, curator, person, domain) = await SceneAsync();
        _ = await screen.GrantAsync(curator.Id, person.Name, domain, GrantsDatabase.Terms(30), Token);

        var refused = new[]
        {
            await database.RefusedToAppAsync($"UPDATE public.domain_grant SET expires_at = expires_at + interval '1 year' WHERE person_id = {person.Id}"),
            await database.RefusedToAppAsync($"UPDATE public.domain_grant SET revoked_at = now() WHERE person_id = {person.Id}"),
            await database.RefusedToAppAsync($"UPDATE public.domain_grant SET granted_by_person = NULL WHERE person_id = {person.Id}"),
            await database.RefusedToAppAsync($"DELETE FROM public.domain_grant WHERE person_id = {person.Id}"),
            await database.RefusedToAppAsync("TRUNCATE public.domain_grant"),
        };
        var revoked = await screen.RevokeAsync(curator.Id, await GrantOfAsync(person.Id), person.Name, domain, Token);

        Assert.All(refused, refusal => Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refusal.SqlState));
        Assert.Equal(DomainGrantOutcome.Revoked, revoked);
    }

    [DatabaseFact]
    public async Task GrantTheApplicationWritesWithoutItsAuthorIsRefusedByTheDatabase()
    {
        var (_, _, person, domain) = await SceneAsync();

        var refusal = await database.RefusedToAppAsync(
            "INSERT INTO public.domain_grant (person_id, domain_id, expires_at, purpose, term_reference, function_name) " +
            $"SELECT {person.Id}, id, now() + interval '30 days', '{GrantsDatabase.Purpose}', '{GrantsDatabase.Term}', 'Anotação' FROM public.domain WHERE name = '{domain}'");

        Assert.Equal((PostgresErrorCodes.CheckViolation, "domain_grant_has_author"), (refusal.SqlState, refusal.ConstraintName));
        Assert.Equal("0", await database.TextAsync($"SELECT count(*) FROM public.domain_grant WHERE person_id = {person.Id}"));
    }

    public async ValueTask DisposeAsync()
    {
        if (owner is not null)
        {
            await owner.DisposeAsync();
        }
    }

    private async Task<long> GrantOfAsync(long personId) =>
        long.Parse(await database.TextAsync($"SELECT max(id) FROM public.domain_grant WHERE person_id = {personId}"), CultureInfo.InvariantCulture);

    private static string EventsOf(long personId) =>
        "SELECT string_agg(concat_ws(',', COALESCE(e.actor_person_id::text, 'system'), e.step), ';' ORDER BY e.sequence) " +
        "FROM public.custody_event e JOIN public.domain_grant g ON e.item_kind = 'domain_grant' AND e.item_id = g.id " +
        $"WHERE g.person_id = {personId}";

    /// <summary>The registry over the application's role, as the screen holds it, a curator who acts, a person granted and a domain.</summary>
    private async Task<(DomainGrantRegistry Screen, (long Id, string Name) Curator, (long Id, string Name) Person, string Domain)> SceneAsync()
    {
        owner ??= await database.OwnerAsync();
        return (new DomainGrantRegistry(await database.ApplicationAsync()), await database.NewCuratorAsync(), await database.NewCuratorAsync(), await GrantsDatabase.NewDomainAsync(owner));
    }
}
