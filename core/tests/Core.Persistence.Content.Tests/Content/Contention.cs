using System.Diagnostics.CodeAnalysis;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>The wait of a test for the writing it started to block on one not yet committed, with no clock to depend on.</summary>
internal static class Contention
{
    private const string Waiting = "SELECT count(*) FROM pg_stat_activity WHERE datname = @database AND wait_event_type = 'Lock'";

    /// <summary>Starts the writing while what it writes is held, so that it passed its checks before, and lets it go after the statement given, failing at once if the writing ends without waiting; the sessions are how many of the writing wait.</summary>
    [SuppressMessage("Security", "CA2100", Justification = "The statements are literals of the calling test, never input.")]
    internal static async Task<T> WhileHeldAsync<T>(ContentWorld world, Func<Task<T>> writing, string holding, string beforeLetGo, int sessions = 1)
    {
        var token = TestContext.Current.CancellationToken;
        await using var holder = await Sql.OpenAsync(world.Database.OwnerConnectionString);
        await using var held = await holder.BeginTransactionAsync(token);
        await using (var hold = new NpgsqlCommand(holding, holder, held))
        {
            _ = await hold.ExecuteNonQueryAsync(token);
        }

        var started = writing();
        await UntilSomeoneWaitsAsync(world, sessions, started);
        await using (var last = new NpgsqlCommand(beforeLetGo, holder, held))
        {
            _ = await last.ExecuteNonQueryAsync(token);
        }

        await held.CommitAsync(token);
        return await started;
    }

    /// <summary>Returns once as many sessions of the database of the world as given wait for a lock, and fails if they do not, or as soon as one of the writings given ends without waiting.</summary>
    internal static async Task UntilSomeoneWaitsAsync(ContentWorld world, int sessions = 1, params Task[] writing)
    {
        var token = TestContext.Current.CancellationToken;
        var server = await PostgresFixture.SharedAsync();
        await using var connection = await Sql.OpenAsync(server.SuperuserConnectionString);
        await using var command = new NpgsqlCommand(Waiting, connection);
        _ = command.Parameters.AddWithValue("database", new NpgsqlConnectionStringBuilder(world.Database.OwnerConnectionString).Database!);
        var deadline = DateTimeOffset.UtcNow.AddSeconds(30);
        while ((long)(await command.ExecuteScalarAsync(token))! < sessions)
        {
            if (writing.FirstOrDefault(one => one.IsCompleted) is { } ended)
            {
                Assert.Fail($"The writing ended without waiting for the first: {ended.Exception?.GetBaseException().ToString() ?? ended.Status.ToString()}");
            }

            Assert.True(DateTimeOffset.UtcNow < deadline, "The second writing did not wait for the first.");
            await Task.Delay(50, token);
        }
    }
}
