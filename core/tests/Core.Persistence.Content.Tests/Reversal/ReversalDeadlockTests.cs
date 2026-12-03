using Core.Persistence.Content.Reversal;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;
using Npgsql;
using static Core.Persistence.Tests.Reversal.ReversalAsks;

namespace Core.Persistence.Tests.Reversal;

/// <summary>
/// Two authorizations of one request written at once, each waiting on the other: the database ends the one of the application as a deadlock, which pauses, runs again and finds
/// the request closed by the other.
/// </summary>
[Trait("Category", "Database")]
public sealed class ReversalDeadlockTests
{
    /// <summary>Whether another session of the database waits on a lock.</summary>
    private const string SomeoneWaits =
        "SELECT EXISTS (SELECT 1 FROM pg_catalog.pg_stat_activity WHERE datname = pg_catalog.current_database() AND wait_event_type = 'Lock' AND pid <> pg_catalog.pg_backend_pid())";

    /// <summary>The wait before the application looks for a deadlock, in the sessions opened from here on: long enough for the other writer to start waiting first.</summary>
    private const string ApplicationLooksLater =
        "DO $d$ BEGIN EXECUTE pg_catalog.format('ALTER DATABASE %I SET deadlock_timeout = %L', pg_catalog.current_database(), '3s'); END $d$";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task AuthorizationEndedByADeadlockRunsAgainAndFindsTheRequestClosed()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (second, third) = (await SecondCuratorAsync(world), await SecondCuratorAsync(world, "zqx-curator-3"));
        var request = await AskedAsync(world);
        await world.Database.ExecuteAsSuperuserAsync(ApplicationLooksLater);
        await using var other = await Sql.OpenAsync(world.Database.SuperuserConnectionString);
        await HoldThePersonAsync(other, third);
        var clock = new PauseClock();

        var decided = new ReversalRequests(world.DataSource, world.Content, clock).AuthorizeAsync(new ReversalAct(1, request, third), DateTimeOffset.UtcNow.AddDays(7), Token);
        await UntilSomeoneWaitsAsync(world, decided);
        var written = PreparedAuthorization.RunAsync(other, ReversalRows.Authorization, ("domain", 1), ("request", request), ("person", second), ("term", "7 days"));
        _ = await Task.WhenAny(clock.Waited, decided).WaitAsync(TimeSpan.FromMinutes(1), Token);
        await written.WaitAsync(TimeSpan.FromMinutes(1), Token);
        await PreparedAuthorization.RunAsync(other, "COMMIT");
        clock.Advance(TimeSpan.FromSeconds(1));
        var answer = await decided.WaitAsync(TimeSpan.FromMinutes(1), Token);

        Assert.Equal((ReversalOutcome.Closed, null, 1L), (answer.Outcome, answer.Refusal?.Outcome, await CountAsync(world, CountAuthorizations)));
        Assert.Equal(TimeSpan.FromMilliseconds(200), clock.Due);
    }

    /// <summary>
    /// Makes the superuser session one of the domain 1, as the application, that holds the row of the person locked, as no writer of the application does: an authorization by
    /// that person waits on it past the check of its term, and this session never looks for the deadlock itself.
    /// </summary>
    private static async Task HoldThePersonAsync(NpgsqlConnection connection, long person)
    {
        await PreparedAuthorization.RunAsync(connection, "BEGIN");
        await PreparedAuthorization.RunAsync(connection, "SET LOCAL deadlock_timeout = '10min'");
        await PreparedAuthorization.RunAsync(connection, "SELECT 1 FROM public.person WHERE id = @person FOR UPDATE", ("person", person));
        await PreparedAuthorization.RunAsync(connection, "SET LOCAL ROLE app");
        await PreparedAuthorization.RunAsync(connection, "SELECT set_config('app.domain', '1', true)");
    }

    /// <summary>Returns once another session waits on a lock, or once the act ends, or after a minute.</summary>
    private static async Task UntilSomeoneWaitsAsync(ContentWorld world, IAsyncResult deciding)
    {
        await using var connection = await Sql.OpenAsync(world.Database.SuperuserConnectionString);
        await using var command = new NpgsqlCommand(SomeoneWaits, connection);
        for (var tries = 0; tries < 1200 && !deciding.IsCompleted && await command.ExecuteScalarAsync(Token) is not true; tries++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50), Token);
        }
    }
}
