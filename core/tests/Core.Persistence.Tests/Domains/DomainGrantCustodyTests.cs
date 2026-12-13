using Core.Persistence.Custody.Verification;
using Core.Persistence.Domains;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Notices;
using Core.Persistence.Tests.People;
using Npgsql;

namespace Core.Persistence.Tests.Domains;

/// <summary>
/// The purpose and the term of a grant, and the grant in the chain of custody (privacidade/006): a grant keeps the purpose in words and the reference to the term, the grant and its
/// revocation are events of the system about the grant, with the term and never the purpose, a refusal writes no event, and the chain still holds. The table refuses a grant written
/// from now on without the two, keeps those of before as they were, and never takes a change of either.
/// </summary>
[Trait("Category", "Database")]
public sealed class DomainGrantCustodyTests(PeopleDatabase database) : IClassFixture<PeopleDatabase>, IAsyncDisposable
{
    private const string Events = "SELECT count(*) FROM public.custody_event";

    private NpgsqlDataSource? owner;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task AGrantKeepsItsPurposeAndItsTerm()
    {
        var (writing, person, domain) = await SceneAsync();

        _ = await writing.GrantAsync(person.Name, domain, GrantsDatabase.Terms(30), Token);

        Assert.Equal(
            $"{GrantsDatabase.Purpose}|{GrantsDatabase.Term}",
            await database.TextAsync($"SELECT purpose || '|' || term_reference FROM public.domain_grant WHERE person_id = {person.Id}"));
    }

    [DatabaseFact]
    public async Task AGrantIsAnEventOfTheSystemAboutTheGrantWithTheTermAndNeverThePurpose()
    {
        var (writing, person, domain) = await SceneAsync();

        _ = await writing.GrantAsync(person.Name, domain, GrantsDatabase.Terms(30), Token);

        Assert.Equal($"system,domain_granted,administrative_act,{GrantsDatabase.Term}", await database.TextAsync(EventsOf(person.Id)));
        Assert.Equal("0", await database.TextAsync(
            $"SELECT count(*) FROM public.custody_event e WHERE strpos(e::text, '{GrantsDatabase.Purpose}') > 0"));
    }

    [DatabaseFact]
    public async Task ARevocationIsAnEventOfTheSystemAboutTheGrantRevoked()
    {
        var (writing, person, domain) = await SceneAsync();
        _ = await writing.GrantAsync(person.Name, domain, GrantsDatabase.Terms(30), Token);

        _ = await writing.RevokeAsync(person.Name, domain, Token);

        Assert.Equal(
            $"system,domain_granted,administrative_act,{GrantsDatabase.Term};system,domain_grant_revoked,administrative_act",
            await database.TextAsync(EventsOf(person.Id)));
    }

    [DatabaseFact]
    public async Task TheChainHoldsAfterAGrantAndARevocation()
    {
        var (writing, person, domain) = await SceneAsync();
        _ = await writing.GrantAsync(person.Name, domain, GrantsDatabase.Terms(30), Token);
        _ = await writing.RevokeAsync(person.Name, domain, Token);
        var seal = await new ChainSealer(owner!, TimeProvider.System).MakeAsync(Token);

        var verified = await new CustodyVerifier(owner!, TimeProvider.System).VerifyAsync(seal, Token);

        Assert.True(verified.Passed);
    }

    [DatabaseFact]
    public async Task ARefusedGrantOrRevocationWritesNoEvent()
    {
        var (writing, person, domain) = await SceneAsync();
        _ = await writing.GrantAsync(person.Name, domain, GrantsDatabase.Terms(30), Token);
        var (_, other) = await database.NewCuratorAsync();
        var before = await database.TextAsync(Events);

        DomainGrantOutcome[] refused =
        [
            await writing.GrantAsync(person.Name, domain, GrantsDatabase.Terms(60), Token),
            await writing.RevokeAsync(other, domain, Token),
            await writing.GrantAsync(other, domain, GrantsDatabase.Terms(30) with { Purpose = " " }, Token),
        ];

        Assert.Equal([DomainGrantOutcome.AlreadyGranted, DomainGrantOutcome.NotGranted, DomainGrantOutcome.TermsInvalid], refused);
        Assert.Equal(before, await database.TextAsync(Events));
    }

    [DatabaseTheory]
    [InlineData("NULL, NULL", "domain_grant_purpose_required")]
    [InlineData("'zqx-finalidade', NULL", "domain_grant_purpose_with_term")]
    [InlineData("'   ', 'zqx-termo-1'", "domain_grant_purpose_shape")]
    [InlineData("'zqx-finalidade', 'zqx termo'", "domain_grant_term_shape")]
    public async Task AGrantWrittenFromNowOnWithoutThePurposeOrTheTermInShapeIsRefusedByTheTable(string purposeAndTerm, string constraint)
    {
        var (_, person, domain) = await SceneAsync();

        var refusal = await database.RefusedToOwnerAsync(
            "INSERT INTO public.domain_grant (person_id, domain_id, expires_at, function_name, purpose, term_reference) " +
            $"SELECT {person.Id}, id, now() + interval '30 days', 'Curadoria do acervo', {purposeAndTerm} FROM public.domain WHERE name = '{domain}'");

        Assert.Equal((PostgresErrorCodes.CheckViolation, constraint), (refusal.SqlState, refusal.ConstraintName));
    }

    [DatabaseFact]
    public async Task AGrantFromBeforeTheRequirementWithoutPurposeNorTermIsTakenAndStillRead()
    {
        var (_, person, domain) = await SceneAsync();


        var taken = await OldGrantAsync(person.Id, domain);

        Assert.Equal(1, taken);
        Assert.Equal([GrantsDatabase.Curating(domain)], await (await database.ReadingAsync()).GrantedToAsync(person.Id, Token));
    }

    [DatabaseFact]
    public async Task AGrantFromBeforeTheRequirementHasNoEventUntilItsRevocationWhichHasOne()
    {
        var (writing, person, domain) = await SceneAsync();
        _ = await OldGrantAsync(person.Id, domain);
        var before = await database.TextAsync(EventsOf(person.Id));

        var revoked = await writing.RevokeAsync(person.Name, domain, Token);

        Assert.Equal((DomainGrantOutcome.Revoked, string.Empty, "system,domain_grant_revoked,administrative_act"), (revoked, before, await database.TextAsync(EventsOf(person.Id))));
    }

    [DatabaseTheory]
    [InlineData("purpose = 'zqx-outra finalidade'")]
    [InlineData("term_reference = 'zqx-termo/2'")]
    public async Task TheOwnerChangesNeitherThePurposeNorTheTermOfAGrant(string change)
    {
        var (writing, person, domain) = await SceneAsync();
        _ = await writing.GrantAsync(person.Name, domain, GrantsDatabase.Terms(30), Token);

        var refusal = await database.RefusedToOwnerAsync($"UPDATE public.domain_grant SET {change} WHERE person_id = {person.Id}");

        Assert.Equal(PostgresErrorCodes.RestrictViolation, refusal.SqlState);
    }

    public async ValueTask DisposeAsync()
    {
        if (owner is not null)
        {
            await owner.DisposeAsync();
        }
    }

    private static string EventsOf(long personId) =>
        $"SELECT string_agg(concat_ws(',', CASE WHEN e.actor_system THEN 'system' END, e.step, e.reason, e.reference), ';' ORDER BY e.sequence) " +
        "FROM public.custody_event e JOIN public.domain_grant g ON e.item_kind = 'domain_grant' AND e.item_id = g.id " +
        $"WHERE g.person_id = {personId}";

    // A grant written as before the requirement: granted on a day before the migration, without purpose nor term.
    private async Task<int> OldGrantAsync(long personId, string domain)
    {
        await using var insert = owner!.CreateCommand(
            "INSERT INTO public.domain_grant (person_id, domain_id, granted_at, expires_at) "
            + "SELECT @person, id, '2026-12-01T00:00:00Z', now() + interval '30 days' FROM public.domain WHERE name = @domain");
        _ = insert.Parameters.AddWithValue("person", personId);
        _ = insert.Parameters.AddWithValue("domain", domain);
        return await insert.ExecuteNonQueryAsync(Token);
    }

    private async Task<(DomainGrantRegistry Writing, (long Id, string Name) Person, string Domain)> SceneAsync()
    {
        owner ??= await database.OwnerAsync();
        return (new DomainGrantRegistry(owner), await database.NewCuratorAsync(), await GrantsDatabase.NewDomainAsync(owner));
    }
}
