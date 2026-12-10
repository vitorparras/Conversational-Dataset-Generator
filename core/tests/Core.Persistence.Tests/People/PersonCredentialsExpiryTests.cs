using Core.Persistence.Custody;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Notices;

namespace Core.Persistence.Tests.People;

/// <summary>
/// A password set by another person is born expired, and only a password the person sets for themselves leaves it in force (issue #1133). What decides is the last
/// password written: one set by the system, as the first person's is, is not another person's.
/// </summary>
[Trait("Category", "Database")]
public sealed class PersonCredentialsExpiryTests(PeopleDatabase database) : IClassFixture<PeopleDatabase>
{
    private const string Given = "ZQX-SENHA-1133-DADA";
    private const string Own = "ZQX-SENHA-1133-PROPRIA";
    private const int Factor = 2;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task APasswordSetByAnotherPersonIsExpired()
    {
        var (credentials, person, other) = await PeopleAsync();

        _ = PeopleDatabase.Id(await credentials.SetPasswordAsync(person, Given, CustodyAuthor.Person(other), Token));

        Assert.True(await credentials.PasswordExpiredAsync(person, Token));
    }

    [DatabaseFact]
    public async Task APasswordSetAgainByAnotherPersonIsExpired()
    {
        var (credentials, person, other) = await PeopleAsync();
        _ = PeopleDatabase.Id(await credentials.SetPasswordAsync(person, Own, CustodyAuthor.Person(person), Token));

        _ = PeopleDatabase.Id(await credentials.ResetPasswordAsync(person, Given, new PasswordReset(CustodyAuthor.Person(other), SessionsEnded: 0), Token));

        Assert.True(await credentials.PasswordExpiredAsync(person, Token));
    }

    [DatabaseFact]
    public async Task ChangingTheOwnPasswordLeavesItInForce()
    {
        var (credentials, person, other) = await PeopleAsync();
        _ = PeopleDatabase.Id(await credentials.SetPasswordAsync(person, Given, CustodyAuthor.Person(other), Token));

        _ = PeopleDatabase.Id(await credentials.ChangeOwnPasswordAsync(person, Own, sessionsEnded: 0, Token));

        Assert.False(await credentials.PasswordExpiredAsync(person, Token));
    }

    [DatabaseFact]
    public async Task APasswordThePersonSetForThemselvesIsInForce()
    {
        var (credentials, person, other) = await PeopleAsync();
        _ = PeopleDatabase.Id(await credentials.SetPasswordAsync(person, Given, CustodyAuthor.Person(other), Token));

        _ = PeopleDatabase.Id(await credentials.SetPasswordAsync(person, Own, CustodyAuthor.Person(person), Token));

        Assert.False(await credentials.PasswordExpiredAsync(person, Token));
    }

    [DatabaseFact]
    public async Task APasswordSetByTheSystemIsInForce()
    {
        var (credentials, person, _) = await PeopleAsync();

        _ = PeopleDatabase.Id(await credentials.SetPasswordAsync(person, Given, CustodyAuthor.System, Token));

        Assert.False(await credentials.PasswordExpiredAsync(person, Token));
    }

    [DatabaseFact]
    public async Task APersonWithNoPasswordHasNoneExpired()
    {
        var (credentials, person, _) = await PeopleAsync();

        Assert.False(await credentials.PasswordExpiredAsync(person, Token));
    }

    private async Task<(PersonCredentials Credentials, long Person, long Other)> PeopleAsync() =>
        (await database.CredentialsAsync(Factor), await database.NewPersonAsync(), await database.NewPersonAsync());
}
