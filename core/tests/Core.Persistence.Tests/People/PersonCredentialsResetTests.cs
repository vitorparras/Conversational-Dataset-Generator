using Core.Persistence.Custody;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Notices;

namespace Core.Persistence.Tests.People;

/// <summary>
/// A password set again by someone else and the notice of it are written together (issue 713): a notice the database refuses leaves the password as it was, and a reset that is refused tells nothing.
/// </summary>
[Trait("Category", "Database")]
public sealed class PersonCredentialsResetTests : IClassFixture<PeopleDatabase>
{
    private const string Old = "ZQX-SENHA-7130-A";
    private const string Fresh = "ZQX-SENHA-7131-A";
    private const int Factor = 2;

    /// <summary>One more than the table of the notices accepts.</summary>
    private const int TooManySessions = 1_000_000;

    private readonly PeopleDatabase database;

    public PersonCredentialsResetTests(PeopleDatabase database)
    {
        this.database = database;
    }

    [DatabaseFact]
    public async Task ANoticeTheDatabaseRefusesLeavesThePasswordAsItWas()
    {
        var person = await PersonWithAPasswordAsync();
        var credentials = await database.CredentialsAsync(Factor);

        _ = await Assert.ThrowsAsync<InvalidOperationException>(
            () => credentials.ResetPasswordAsync(person, Fresh, new PasswordReset(CustodyAuthor.System, TooManySessions), TestContext.Current.CancellationToken));

        Assert.Equal(PasswordOutcome.Accepted, await credentials.VerifyAsync(person, Old, TestContext.Current.CancellationToken));
        Assert.Equal(PasswordOutcome.Wrong, await credentials.VerifyAsync(person, Fresh, TestContext.Current.CancellationToken));
    }

    [DatabaseFact]
    public async Task ANegativeNumberOfSessionsIsAnErrorAndLeavesThePasswordAsItWas()
    {
        var person = await PersonWithAPasswordAsync();
        var credentials = await database.CredentialsAsync(Factor);

        _ = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => credentials.ResetPasswordAsync(person, Fresh, new PasswordReset(CustodyAuthor.System, -1), TestContext.Current.CancellationToken));

        Assert.Equal(PasswordOutcome.Accepted, await credentials.VerifyAsync(person, Old, TestContext.Current.CancellationToken));
        Assert.Empty(await (await database.NoticesAsync()).UnreadAsync(person, TestContext.Current.CancellationToken));
    }

    [DatabaseFact]
    public async Task APersonNobodyRegisteredIsNotFoundAndNotTold()
    {
        var credentials = await database.CredentialsAsync(Factor);

        var refused = await credentials.ResetPasswordAsync(long.MaxValue, Fresh, new PasswordReset(CustodyAuthor.System, 1), TestContext.Current.CancellationToken);

        Assert.Equal(PersonOutcome.NotFound, refused.Outcome);
        Assert.Empty(await (await database.NoticesAsync()).UnreadAsync(long.MaxValue, TestContext.Current.CancellationToken));
    }

    private async Task<long> PersonWithAPasswordAsync()
    {
        var person = await database.NewPersonAsync();
        _ = PeopleDatabase.Id(await (await database.CredentialsAsync(Factor)).SetPasswordAsync(person, Old, CustodyAuthor.System, TestContext.Current.CancellationToken));
        return person;
    }
}
