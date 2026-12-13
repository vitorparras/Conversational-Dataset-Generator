using Core.Persistence.Custody;
using Core.Persistence.Domains;
using Core.Persistence.People;
using Core.Persistence.Tests.Domains;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.People;
using Npgsql;

namespace Core.Persistence.Tests.Notices;

/// <summary>
/// The notice of a grant that ends (#113 CA-3, #1286): when the lead is reached, who granted through the screen is told, once per grant, with the domain, the person, the period and the
/// purpose; a grant expired or revoked tells nobody. A grant of the command, which no person wrote, or of a person who no longer curates the domain, tells the active curation of the
/// domain by a grant in force, and nobody else: not another function, not a curator whose grant ended, not the grantee; a grant with nobody to tell is counted.
/// </summary>
[Trait("Category", "Database")]
public sealed class GrantEndingNoticeTests(PeopleDatabase database) : IClassFixture<PeopleDatabase>, IAsyncDisposable
{
    private const int LeadDays = 7;
    private const string GrantedBy = "INSERT INTO public.domain_grant (person_id, domain_id, granted_at, expires_at, purpose, term_reference, function_name, granted_by_person) "
        + "SELECT @person, id, now() - interval '20 days', @expires, 'zqx-finalidade', 'zqx-termo/9', 'Anotação', @curator FROM public.domain WHERE name = @domain";
    private const string Revoking = "UPDATE public.domain_grant SET revoked_at = now() WHERE person_id = @person";
    private NpgsqlDataSource? owner;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task EndingNoticeIsCreatedOncePerGrant()
    {
        owner ??= await database.OwnerAsync();
        var domain = await GrantsDatabase.NewDomainAsync(owner);
        var (curator, grantee, far) = (await database.NewCuratorAsync(), await database.NewCuratorAsync(), await database.NewCuratorAsync());
        var (expired, revoked) = (await database.NewCuratorAsync(), await database.NewCuratorAsync());
        Assert.Equal(DomainGrantOutcome.Granted, await new DomainGrantRegistry(owner).GrantAsync(curator.Name, domain, GrantsDatabase.Terms(60), Token));
        var screen = new DomainGrantRegistry(await database.ApplicationAsync());
        Assert.Equal(DomainGrantOutcome.Granted, await screen.GrantAsync(curator.Id, grantee.Name, domain, Annotation(3), Token));
        Assert.Equal(DomainGrantOutcome.Granted, await screen.GrantAsync(curator.Id, far.Name, domain, Annotation(30), Token));
        await GrantedByAsync(curator.Id, expired.Id, domain, TimeSpan.FromDays(-1), revoke: false);
        await GrantedByAsync(curator.Id, revoked.Id, domain, TimeSpan.FromDays(2), revoke: true);
        var notices = await database.NoticesAsync();

        _ = await notices.NotifyEndingGrantsAsync(LeadDays, Token);
        var first = Assert.Single(await notices.UnreadAsync(curator.Id, Token));
        _ = await notices.MarkReadAsync(curator.Id, first.Id, Token);
        _ = await notices.NotifyEndingGrantsAsync(LeadDays, Token);

        Assert.Equal(NoticeCode.GrantEnding, first.Code);
        var told = Assert.IsType<EndingGrant>(first.Grant);
        Assert.Equal(
            (domain, grantee.Name, "Anotação", GrantsDatabase.Purpose, GrantsDatabase.Today(3)),
            (told.Domain, told.Person, told.Function, told.Purpose, DateOnly.FromDateTime(told.ExpiresAt.UtcDateTime).AddDays(-1)));
        Assert.Equal(GrantsDatabase.Today(), DateOnly.FromDateTime(told.GrantedAt.UtcDateTime));
        Assert.Empty(await notices.UnreadAsync(curator.Id, Token));
        Assert.Empty(await notices.UnreadAsync(grantee.Id, Token));
        Assert.Equal("1", await database.TextAsync($"SELECT count(*) FROM public.person_notice WHERE person_id = {curator.Id}"));
    }

    [DatabaseFact]
    public async Task EndingNoticeOfACommandGrantGoesToCurationOfTheDomain()
    {
        owner ??= await database.OwnerAsync();
        var (domain, elsewhere) = (await GrantsDatabase.NewDomainAsync(owner), await GrantsDatabase.NewDomainAsync(owner));
        var (curator, grantee, otherCurator) = (await database.NewCuratorAsync(), await database.NewCuratorAsync(), await database.NewCuratorAsync());
        var (annotator, lapsed) = (await database.NewCuratorAsync(), await database.NewCuratorAsync());
        var command = new DomainGrantRegistry(owner);
        Assert.Equal(DomainGrantOutcome.Granted, await command.GrantAsync(curator.Name, domain, GrantsDatabase.Terms(60), Token));
        Assert.Equal(DomainGrantOutcome.Granted, await command.GrantAsync(otherCurator.Name, elsewhere, GrantsDatabase.Terms(60), Token));
        Assert.Equal(DomainGrantOutcome.Granted, await command.GrantAsync(annotator.Name, domain, Annotation(60), Token));
        Assert.Equal(DomainGrantOutcome.Granted, await command.GrantAsync(grantee.Name, domain, GrantsDatabase.Terms(2), Token));
        await database.ExpiredGrantAsync(lapsed.Id, domain);
        var notices = await database.NoticesAsync();

        _ = await notices.NotifyEndingGrantsAsync(LeadDays, Token);

        var told = Assert.Single(await notices.UnreadAsync(curator.Id, Token));
        Assert.Equal((NoticeCode.GrantEnding, domain, grantee.Name), (told.Code, told.Grant?.Domain, told.Grant?.Person));
        Assert.Empty(await notices.UnreadAsync(grantee.Id, Token));
        Assert.Empty(await notices.UnreadAsync(otherCurator.Id, Token));
        Assert.Empty(await notices.UnreadAsync(annotator.Id, Token));
        Assert.Empty(await notices.UnreadAsync(lapsed.Id, Token));
    }

    [DatabaseTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EndingNoticeOfAGrantWhoseGrantorLeftGoesToCurationOfTheDomain(bool deactivated)
    {
        owner ??= await database.OwnerAsync();
        var domain = await GrantsDatabase.NewDomainAsync(owner);
        var (curator, grantor, grantee) = (await database.NewCuratorAsync(), await database.NewCuratorAsync(), await database.NewCuratorAsync());
        var command = new DomainGrantRegistry(owner);
        Assert.Equal(DomainGrantOutcome.Granted, await command.GrantAsync(curator.Name, domain, GrantsDatabase.Terms(60), Token));
        Assert.Equal(DomainGrantOutcome.Granted, await command.GrantAsync(grantor.Name, domain, GrantsDatabase.Terms(60), Token));
        Assert.Equal(DomainGrantOutcome.Granted, await new DomainGrantRegistry(await database.ApplicationAsync()).GrantAsync(grantor.Id, grantee.Name, domain, Annotation(3), Token));
        await GrantorLeavesAsync(grantor, domain, deactivated);
        var notices = await database.NoticesAsync();

        var nobody = await notices.NotifyEndingGrantsAsync(LeadDays, Token);

        var told = Assert.Single(await notices.UnreadAsync(curator.Id, Token));
        Assert.Equal((domain, grantee.Name, 0), (told.Grant?.Domain, told.Grant?.Person, nobody));
        Assert.Equal("0", await database.TextAsync($"SELECT count(*) FROM public.person_notice WHERE person_id = {grantor.Id}"));
    }

    [DatabaseFact]
    public async Task EndingGrantWithNobodyToTellIsCountedAndTellsNobody()
    {
        owner ??= await database.OwnerAsync();
        var domain = await GrantsDatabase.NewDomainAsync(owner);
        var grantee = await database.NewCuratorAsync();
        Assert.Equal(DomainGrantOutcome.Granted, await new DomainGrantRegistry(owner).GrantAsync(grantee.Name, domain, GrantsDatabase.Terms(2), Token));
        var notices = await database.NoticesAsync();

        var nobody = await notices.NotifyEndingGrantsAsync(LeadDays, Token);

        Assert.Equal(1, nobody);
        Assert.Equal("0", await database.TextAsync(
            $"SELECT count(*) FROM public.person_notice n JOIN public.domain_grant g ON g.id = n.grant_id WHERE g.person_id = {grantee.Id}"));
    }

    public async ValueTask DisposeAsync()
    {
        if (owner is not null)
        {
            await owner.DisposeAsync();
        }
    }

    /// <summary>A grant by the curator given, written as the owner so that it may already have ended, and revoked when asked.</summary>
    private async Task GrantedByAsync(long curator, long person, string domain, TimeSpan fromNow, bool revoke)
    {
        await using (var command = owner!.CreateCommand(GrantedBy))
        {
            _ = command.Parameters.AddWithValue("curator", curator);
            _ = command.Parameters.AddWithValue("person", person);
            _ = command.Parameters.AddWithValue("domain", domain);
            _ = command.Parameters.AddWithValue("expires", DateTimeOffset.UtcNow.Add(fromNow));
            Assert.Equal(1, await command.ExecuteNonQueryAsync(Token));
        }

        if (revoke)
        {
            await using var revoking = owner.CreateCommand(Revoking);
            _ = revoking.Parameters.AddWithValue("person", person);
            Assert.Equal(1, await revoking.ExecuteNonQueryAsync(Token));
        }
    }

    /// <summary>The grantor stops curating the domain: deactivated in the registry, or still active with the grant of curation there revoked.</summary>
    private async Task GrantorLeavesAsync((long Id, string Name) grantor, string domain, bool deactivated)
    {
        if (deactivated)
        {
            _ = PeopleDatabase.Id(await (await database.RegistryAsync()).DeactivateAsync(grantor.Id, CustodyAuthor.System, Token));
            return;
        }

        Assert.Equal(DomainGrantOutcome.Revoked, await new DomainGrantRegistry(owner!).RevokeAsync(grantor.Name, domain, Token));
    }

    private static DomainGrantTerms Annotation(int days) => new(GrantsDatabase.Today(days), GrantsDatabase.Purpose, GrantsDatabase.Term, "Anotação");
}
