using Core.Persistence.Custody;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Notices;

namespace Core.Persistence.Tests.People;

/// <summary>
/// Issuing a link that resets a password, against a real server: it stops the password in force, tells the person and records the act in the chain together, so that a notice the
/// database refuses leaves the password as it was, and a refused issue tells nothing and gives no code.
/// </summary>
[Trait("Category", "Database")]
public sealed class PasswordResetLinkIssueTests : IClassFixture<PeopleDatabase>
{
    private const string Old = "ZQX-SENHA-6000-A";
    private const int Factor = 2;

    /// <summary>One more than the table of the notices accepts.</summary>
    private const int TooManySessions = 1_000_000;

    private readonly PeopleDatabase database;

    public PasswordResetLinkIssueTests(PeopleDatabase database)
    {
        this.database = database;
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task IssuingALinkStopsTheCurrentPassword()
    {
        var (person, admin) = await PeopleAsync();

        var issued = await (await LinksAsync()).IssueAsync(new LinkRequest(person, admin, 2, LinkVia.Manual), Token);

        Assert.Equal(PersonOutcome.Done, issued.Result.Outcome);
        Assert.NotNull(issued.Code);
        Assert.Equal(PasswordOutcome.Wrong, await (await database.CredentialsAsync(Factor)).VerifyAsync(person, Old, Token));
        Assert.Equal(2, Assert.Single(await (await database.NoticesAsync()).UnreadAsync(person, Token)).SessionsEnded);
    }

    [DatabaseFact]
    public async Task TheLinksIssuedAreCountedForTheirPersonAlone()
    {
        var (person, admin) = await PeopleAsync();
        var (other, _) = await PeopleAsync();
        var links = await LinksAsync();

        var before = await links.IssuedOfAsync(person, Token);
        _ = await links.IssueAsync(new LinkRequest(person, admin, 0, LinkVia.Manual), Token);
        _ = await links.IssueAsync(new LinkRequest(person, admin, 0, LinkVia.Manual), Token);

        Assert.Equal((0L, 2L, 0L), (before, await links.IssuedOfAsync(person, Token), await links.IssuedOfAsync(other, Token)));
    }

    [DatabaseFact]
    public async Task TheIssueGoesToTheChainWithWhoForWhomSessionsAndVia()
    {
        var (person, admin) = await PeopleAsync();

        _ = await (await LinksAsync()).IssueAsync(new LinkRequest(person, admin, 3, LinkVia.Email), Token);

        Assert.Equal(
            $"{person}|person|{admin}|administrative_act|sessions/3/via/email",
            await database.TextAsync($"SELECT concat_ws('|', item_id, item_kind, actor_person_id, reason, reference) FROM public.custody_event WHERE step = 'password_reset_issued' AND item_id = {person}"));
    }

    [DatabaseFact]
    public async Task ANoticeTheDatabaseRefusesLeavesThePasswordAsItWasAndIssuesNoLink()
    {
        var (person, admin) = await PeopleAsync();
        var links = await database.CountAsync("password_reset_link");

        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => LinksThenIssueAsync(new LinkRequest(person, admin, TooManySessions, LinkVia.Manual)));

        Assert.Equal(PasswordOutcome.Accepted, await (await database.CredentialsAsync(Factor)).VerifyAsync(person, Old, Token));
        Assert.Equal(links, await database.CountAsync("password_reset_link"));
    }

    [DatabaseFact]
    public async Task ANegativeNumberOfSessionsIsAnErrorAndLeavesThePasswordAsItWas()
    {
        var (person, admin) = await PeopleAsync();

        _ = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => LinksThenIssueAsync(new LinkRequest(person, admin, -1, LinkVia.Manual)));

        Assert.Equal(PasswordOutcome.Accepted, await (await database.CredentialsAsync(Factor)).VerifyAsync(person, Old, Token));
        Assert.Empty(await (await database.NoticesAsync()).UnreadAsync(person, Token));
    }

    [DatabaseFact]
    public async Task APersonNobodyRegisteredIsNotFoundNotToldAndGetsNoCode()
    {
        var (_, admin) = await PeopleAsync();

        var refused = await (await LinksAsync()).IssueAsync(new LinkRequest(long.MaxValue, admin, 1, LinkVia.Manual), Token);

        Assert.Equal((PersonOutcome.NotFound, null), (refused.Result.Outcome, refused.Code));
        Assert.Empty(await (await database.NoticesAsync()).UnreadAsync(long.MaxValue, Token));
    }

    [DatabaseFact]
    public async Task ADeactivatedPersonIsRefusedAndKeepsNoLink()
    {
        var (person, admin) = await PeopleAsync();
        _ = await (await database.RegistryAsync()).DeactivateAsync(person, CustodyAuthor.System, Token);
        var links = await database.CountAsync("password_reset_link");

        var refused = await (await LinksAsync()).IssueAsync(new LinkRequest(person, admin, 0, LinkVia.Manual), Token);

        Assert.Equal((PersonOutcome.Deactivated, null), (refused.Result.Outcome, refused.Code));
        Assert.Equal(links, await database.CountAsync("password_reset_link"));
    }

    private async Task<IssuedLink> LinksThenIssueAsync(LinkRequest request) => await (await LinksAsync()).IssueAsync(request, Token);

    private Task<PasswordResetLinks> LinksAsync() => database.LinksAsync(Factor, TimeProvider.System);

    private async Task<(long Person, long Admin)> PeopleAsync()
    {
        var person = await database.NewPersonAsync();
        _ = PeopleDatabase.Id(await (await database.CredentialsAsync(Factor)).SetPasswordAsync(person, Old, CustodyAuthor.System, Token));
        return (person, await database.NewPersonAsync());
    }
}
