using System.Diagnostics.CodeAnalysis;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;
using Npgsql;
using static Core.Persistence.Tests.Reversal.ReversalAsks;

namespace Core.Persistence.Tests.Reversal;

/// <summary>
/// Two authorizations of one request written straight to the database, apart from the serializable transaction of the storage (issue 915): under read committed the second waits for
/// the first and is refused once it sees it, and under repeatable read, whose check cannot see a commit after its start, none is written.
/// </summary>
[Trait("Category", "Database")]
public sealed class ReversalDirectAuthorizationTests
{
    private const string WaitingOnALock = "SELECT count(*) FROM pg_stat_activity WHERE pid = @pid AND wait_event_type = 'Lock'";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task SecondDirectAuthorizationUnderReadCommittedWaitsAndIsClosed()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (request, second) = (await ReversalRows.RequestAsync(world, 1, 3), await SecondCuratorAsync(world));
        await using var first = await BeginAsync(world, "BEGIN ISOLATION LEVEL READ COMMITTED");
        await RunAsync(first, ReversalRows.Authorization, ("domain", 1), ("request", request), ("person", 1L), ("term", "7 days"));
        await using var other = await BeginAsync(world, "BEGIN ISOLATION LEVEL READ COMMITTED");
        var pid = other.ProcessID;

        var written = RunAsync(other, ReversalRows.Authorization, ("domain", 1), ("request", request), ("person", second), ("term", "7 days"));
        await WaitUntilWaitingAsync(world, pid);
        await RunAsync(first, "COMMIT");

        PostgresException? refused = null;
        try
        {
            await written;
        }
        catch (PostgresException failed)
        {
            refused = failed;
        }

        Assert.Equal(("CE007", "reversal_authorization_closed"), (refused?.SqlState, refused?.ConstraintName));
        Assert.Equal(1L, await CountAsync(world, CountAuthorizations));
    }

    [DatabaseFact]
    public async Task DirectAuthorizationUnderRepeatableReadIsRefused()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ReversalRows.RequestAsync(world, 1, 3);
        await using var writer = await BeginAsync(world, "BEGIN ISOLATION LEVEL REPEATABLE READ");

        var refused = await Assert.ThrowsAsync<PostgresException>(
            () => RunAsync(writer, ReversalRows.Authorization, ("domain", 1), ("request", request), ("person", 1L), ("term", "7 days")));

        Assert.Equal(("CE007", "reversal_authorization_isolation"), (refused.SqlState, refused.ConstraintName));
        Assert.Equal(0L, await CountAsync(world, CountAuthorizations));
    }

    /// <summary>A connection of the application with a transaction begun as given and the domain 1 declared in it.</summary>
    private static async Task<NpgsqlConnection> BeginAsync(ContentWorld world, string begin)
    {
        var connection = await Sql.OpenAsync(world.Database.AppConnectionString);
        await RunAsync(connection, begin);
        await RunAsync(connection, "SELECT set_config('app.domain', '1', true)");
        return connection;
    }

    /// <summary>Waits until the session is held by a lock, as a writer that waits for another is; the sessions of the application see one another.</summary>
    private static async Task WaitUntilWaitingAsync(ContentWorld world, int pid)
    {
        await using var watcher = await Sql.OpenAsync(world.Database.AppConnectionString);
        await using var command = new NpgsqlCommand(WaitingOnALock, watcher);
        _ = command.Parameters.AddWithValue("pid", pid);
        var deadline = DateTimeOffset.UtcNow.AddSeconds(30);
        while ((long)(await command.ExecuteScalarAsync(Token))! == 0)
        {
            Assert.True(DateTimeOffset.UtcNow < deadline, "The second authorization did not wait for the first.");
            await Task.Delay(50, Token);
        }
    }

    [SuppressMessage("Security", "CA2100", Justification = "The statements are literals of this class and of ReversalRows, never input.")]
    private static async Task RunAsync(NpgsqlConnection connection, string statement, params (string Name, object Value)[] parameters)
    {
        await using var command = new NpgsqlCommand(statement, connection);
        foreach (var (name, value) in parameters)
        {
            _ = command.Parameters.AddWithValue(name, value);
        }

        _ = await command.ExecuteNonQueryAsync(Token);
    }
}
