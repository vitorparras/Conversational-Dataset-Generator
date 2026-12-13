using Core.Persistence.People;
using Npgsql;

namespace Core.Persistence.Tests.Fixtures;

/// <summary>The notice of a password reset, made by the act that tells of it, for the tests that are about the notice and not the act.</summary>
public static class PasswordResets
{
    /// <summary>Resets the password of the person by a link, which tells them how many sessions that ended, and defines the password given through the link.</summary>
    /// <param name="dataSource">The data source with the credential of the application.</param>
    /// <param name="personId">An active person; the person is also the author of the reset, so that no one else needs to exist.</param>
    /// <param name="sessionsEnded">The number the notice tells.</param>
    /// <param name="password">The password the person is left with.</param>
    public static async Task TellPasswordResetAsync(this NpgsqlDataSource dataSource, long personId, int sessionsEnded, string password)
    {
        var links = new PasswordResetLinks(dataSource, new PasswordDerivation(1), TimeSpan.FromHours(1), TimeProvider.System);

        var issued = await links.IssueAsync(new LinkRequest(personId, personId, sessionsEnded, LinkVia.Manual), TestContext.Current.CancellationToken);
        var defined = await links.DefineAsync(issued.Code, password, TestContext.Current.CancellationToken);

        Assert.Equal((PersonOutcome.Done, PersonOutcome.Done), (issued.Result.Outcome, defined.Outcome));
    }
}
