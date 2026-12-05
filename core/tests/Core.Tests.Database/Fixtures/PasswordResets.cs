using Core.Persistence.Custody;
using Core.Persistence.People;
using Npgsql;

namespace Core.Persistence.Tests.Fixtures;

/// <summary>The notice of a password set again, made by the act that tells of it, for the tests that are about the notice and not the act.</summary>
public static class PasswordResets
{
    /// <summary>Sets the password of the person again, which tells them how many sessions that ended.</summary>
    /// <param name="dataSource">The data source with the credential of the application.</param>
    /// <param name="personId">An active person.</param>
    /// <param name="sessionsEnded">The number the notice tells.</param>
    /// <param name="password">The password the person is left with.</param>
    public static async Task TellPasswordResetAsync(this NpgsqlDataSource dataSource, long personId, int sessionsEnded, string password)
    {
        var credentials = new PersonCredentials(dataSource, new PasswordDerivation(1));

        var result = await credentials.ResetPasswordAsync(personId, password, new PasswordReset(CustodyAuthor.System, sessionsEnded), TestContext.Current.CancellationToken);

        Assert.Equal(PersonOutcome.Done, result.Outcome);
    }
}
