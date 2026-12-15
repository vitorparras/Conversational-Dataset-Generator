using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>The wait of a test for the writing it started to block on one not yet committed, with no clock to depend on.</summary>
internal static class Contention
{
    private const string Waiting = "SELECT count(*) FROM pg_stat_activity WHERE datname = @database AND wait_event_type = 'Lock'";

    /// <summary>Returns once as many sessions of the database of the world as given wait for a lock, and fails if they do not.</summary>
    internal static async Task UntilSomeoneWaitsAsync(ContentWorld world, int sessions = 1)
    {
        var token = TestContext.Current.CancellationToken;
        var server = await PostgresFixture.SharedAsync();
        await using var connection = await Sql.OpenAsync(server.SuperuserConnectionString);
        await using var command = new NpgsqlCommand(Waiting, connection);
        _ = command.Parameters.AddWithValue("database", new NpgsqlConnectionStringBuilder(world.Database.OwnerConnectionString).Database!);
        var deadline = DateTimeOffset.UtcNow.AddSeconds(30);
        while ((long)(await command.ExecuteScalarAsync(token))! < sessions)
        {
            Assert.True(DateTimeOffset.UtcNow < deadline, "The second writing did not wait for the first.");
            await Task.Delay(50, token);
        }
    }
}
