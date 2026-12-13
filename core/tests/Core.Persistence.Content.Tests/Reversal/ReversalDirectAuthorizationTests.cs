using System.Diagnostics.CodeAnalysis;
using Core.Persistence.Content.Reversal;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;
using Npgsql;
using static Core.Persistence.Tests.Reversal.ReversalAsks;

namespace Core.Persistence.Tests.Reversal;

/// <summary>
/// Two authorizations of one request, one of them written straight to the database (issue 915): whatever the isolation of each, and whichever is written first, the second waits
/// for the first and is refused once it commits, so that never two hold at once; and the moment of an authorization is the database's, not the writer's.
/// </summary>
[Trait("Category", "Database")]
public sealed class ReversalDirectAuthorizationTests
{
    private const string OneInForce = "reversal_authorization_one_in_force";

    private const string WaitingOnALock = "SELECT count(*) FROM pg_stat_activity WHERE datname = pg_catalog.current_database() AND wait_event_type = 'Lock'";

    /// <summary>An authorization by the person 1 that names its own moment, eight days ahead, with its event; whether the moment written is the one of the transaction.</summary>
    private const string MomentChosen =
        "WITH a AS (INSERT INTO content.reversal_authorization (domain_id, request_id, authorized_by, authorized_at, valid_until) "
        + "VALUES (1, @request, 1, now() + interval '8 days', now() + interval '9 days') RETURNING id, request_id, authorized_at), "
        + "e AS (INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, reference) "
        + "SELECT 1, false, 'reversal_authorization', a.id, 'reversal_authorized', 'administrative_act', a.request_id::text FROM a) "
        + "SELECT a.authorized_at = now() FROM a";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task SecondDirectAuthorizationUnderReadCommittedWaitsAndIsRefused()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (request, second) = (await ReversalRows.RequestAsync(world, 1, 3), await SecondCuratorAsync(world));
        await using var first = await BeginAsync(world.Database.AppConnectionString, "BEGIN ISOLATION LEVEL READ COMMITTED");
        await RunAsync(first, ReversalRows.Authorization, ("domain", 1), ("request", request), ("person", 1L), ("term", "7 days"));

        var written = AuthorizeInASessionOfItsOwnAsync(world.Database.AppConnectionString, (request, second));
        await WaitUntilWaitingAsync(world);
        await RunAsync(first, "COMMIT");

        var refused = await Assert.ThrowsAsync<PostgresException>(() => written.WaitAsync(TimeSpan.FromMinutes(1), Token));
        Assert.Equal((PostgresErrorCodes.ExclusionViolation, OneInForce, 1L), (refused.SqlState, refused.ConstraintName, await CountAsync(world, CountAuthorizations)));
    }

    [DatabaseFact]
    public async Task DirectAuthorizationWhileASerializableOneCommitsWaitsAndIsRefused()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (request, second) = (await ReversalRows.RequestAsync(world, 1, 3), await SecondCuratorAsync(world));
        await using var first = await PreparedAuthorization.PrepareAsync(world, request, second);

        var written = AuthorizeInASessionOfItsOwnAsync(world.Database.AppConnectionString, (request, 1));
        await WaitUntilWaitingAsync(world);
        await first.CommitAsync();

        var refused = await Assert.ThrowsAsync<PostgresException>(() => written.WaitAsync(TimeSpan.FromMinutes(1), Token));
        Assert.Equal((PostgresErrorCodes.ExclusionViolation, OneInForce, 1L), (refused.SqlState, refused.ConstraintName, await CountAsync(world, CountAuthorizations)));
    }

    [DatabaseFact]
    public async Task AuthorizationByTheStorageWhileADirectOneCommitsIsClosed()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (request, second) = (await AskedAsync(world), await SecondCuratorAsync(world));
        await using var first = await BeginAsync(world.Database.AppConnectionString, "BEGIN ISOLATION LEVEL READ COMMITTED");
        await RunAsync(first, ReversalRows.Authorization, ("domain", 1), ("request", request), ("person", 1L), ("term", "7 days"));
        var clock = new PauseClock();

        var decided = new ReversalRequests(world.DataSource, world.Content, clock).AuthorizeAsync(new ReversalAct(1, request, second), DateTimeOffset.UtcNow.AddDays(7), Token);
        await WaitUntilWaitingAsync(world);
        await RunAsync(first, "COMMIT");
        _ = await Task.WhenAny(clock.Waited, decided).WaitAsync(TimeSpan.FromMinutes(1), Token);
        clock.Advance(TimeSpan.FromSeconds(1));

        var answer = await decided.WaitAsync(TimeSpan.FromMinutes(1), Token);
        Assert.Equal((ReversalOutcome.Closed, 1L), (answer.Outcome, await CountAsync(world, CountAuthorizations)));
    }

    [DatabaseFact]
    public async Task DirectWriterDoesNotChooseTheMomentOfItsAuthorization()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ReversalRows.RequestAsync(world, 1, 3);

        var atTheMomentOfTheDatabase = await world.InDomainAsync(1, MomentChosen, ("request", request));

        Assert.True(Assert.IsType<bool>(atTheMomentOfTheDatabase));
    }

    /// <summary>A connection of the application with a transaction begun as given and the domain 1 declared in it.</summary>
    private static async Task<NpgsqlConnection> BeginAsync(string connectionString, string begin)
    {
        var connection = await Sql.OpenAsync(connectionString);
        await RunAsync(connection, begin);
        await RunAsync(connection, "SELECT set_config('app.actor', 'system:copy', true), set_config('app.domain', '1', true)");
        return connection;
    }

    /// <summary>The authorization of the request by the person in a read committed transaction of a connection of its own, committed and closed once the write ends.</summary>
    private static async Task AuthorizeInASessionOfItsOwnAsync(string connectionString, (long Request, long Person) of)
    {
        await using var other = await BeginAsync(connectionString, "BEGIN ISOLATION LEVEL READ COMMITTED");
        await RunAsync(other, ReversalRows.Authorization, ("domain", 1), ("request", of.Request), ("person", of.Person), ("term", "7 days"));
        await RunAsync(other, "COMMIT");
    }

    /// <summary>Waits until a session of the database is held by a lock, as a writer that waits for another is; the sessions of the application see one another.</summary>
    private static async Task WaitUntilWaitingAsync(ContentWorld world)
    {
        await using var watcher = await Sql.OpenAsync(world.Database.AppConnectionString);
        await using var command = new NpgsqlCommand(WaitingOnALock, watcher);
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
