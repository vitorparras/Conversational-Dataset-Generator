using Core.Persistence.Domains;
using Core.Persistence.People;
using Core.Persistence.Tests.Domains;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.People;
using Npgsql;

namespace Core.Persistence.Tests.Notices;

/// <summary>
/// The notice of a grant that ends (#113 CA-3, #1286): when the lead is reached, who granted through the screen is told, once per grant, with the domain, the person, the period and the
/// purpose; a grant of the command, which no person wrote, tells the curation of the domain, and nobody else.
/// </summary>
[Trait("Category", "Database")]
public sealed class GrantEndingNoticeTests(PeopleDatabase database) : IClassFixture<PeopleDatabase>, IAsyncDisposable
{
    private const int LeadDays = 7;
    private NpgsqlDataSource? owner;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task EndingNoticeIsCreatedOncePerGrant()
    {
        owner ??= await database.OwnerAsync();
        var domain = await GrantsDatabase.NewDomainAsync(owner);
        var (curator, grantee, far) = (await database.NewCuratorAsync(), await database.NewCuratorAsync(), await database.NewCuratorAsync());
        Assert.Equal(DomainGrantOutcome.Granted, await new DomainGrantRegistry(owner).GrantAsync(curator.Name, domain, GrantsDatabase.Terms(60), Token));
        var screen = new DomainGrantRegistry(await database.ApplicationAsync());
        Assert.Equal(DomainGrantOutcome.Granted, await screen.GrantAsync(curator.Id, grantee.Name, domain, Annotation(3), Token));
        Assert.Equal(DomainGrantOutcome.Granted, await screen.GrantAsync(curator.Id, far.Name, domain, Annotation(30), Token));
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
        var command = new DomainGrantRegistry(owner);
        Assert.Equal(DomainGrantOutcome.Granted, await command.GrantAsync(curator.Name, domain, GrantsDatabase.Terms(60), Token));
        Assert.Equal(DomainGrantOutcome.Granted, await command.GrantAsync(otherCurator.Name, elsewhere, GrantsDatabase.Terms(60), Token));
        Assert.Equal(DomainGrantOutcome.Granted, await command.GrantAsync(grantee.Name, domain, Annotation(2), Token));
        var notices = await database.NoticesAsync();

        _ = await notices.NotifyEndingGrantsAsync(LeadDays, Token);

        var told = Assert.Single(await notices.UnreadAsync(curator.Id, Token));
        Assert.Equal((NoticeCode.GrantEnding, domain, grantee.Name), (told.Code, told.Grant?.Domain, told.Grant?.Person));
        Assert.Empty(await notices.UnreadAsync(grantee.Id, Token));
        Assert.Empty(await notices.UnreadAsync(otherCurator.Id, Token));
    }

    public async ValueTask DisposeAsync()
    {
        if (owner is not null)
        {
            await owner.DisposeAsync();
        }
    }

    private static DomainGrantTerms Annotation(int days) => new(GrantsDatabase.Today(days), GrantsDatabase.Purpose, GrantsDatabase.Term, "Anotação");
}
