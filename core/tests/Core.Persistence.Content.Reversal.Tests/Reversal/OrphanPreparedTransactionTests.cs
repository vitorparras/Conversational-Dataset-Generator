using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Reversal;

/// <summary>
/// A transaction prepared by a test that died before disposing of it, as a mutation that times out leaves on a server kept between runs: the drop of its database goes through
/// all the same, and takes the transaction with it.
/// </summary>
[Trait("Category", "Database")]
public sealed class OrphanPreparedTransactionTests
{
    private const string Left =
        "SELECT (SELECT count(*) FROM pg_catalog.pg_database WHERE datname = @database) || '|' || (SELECT count(*) FROM pg_catalog.pg_prepared_xacts WHERE gid = @gid)";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task PreparedTransactionLeftInTheDatabaseDoesNotStopItsDrop()
    {
        await using var database = await ScratchDatabase.CreateAsync();
        var name = new NpgsqlConnectionStringBuilder(database.SuperuserConnectionString).Database!;
        var gid = $"zqx-autorizacao-{Guid.NewGuid():N}";
        await using (var connection = await Sql.OpenAsync(database.SuperuserConnectionString))
        {
            await PreparedAuthorization.RunAsync(connection, "BEGIN");
            await PreparedAuthorization.RunAsync(connection, $"PREPARE TRANSACTION '{gid}'");
        }

        await database.DisposeAsync();

        await using var server = await Sql.OpenAsync((await PostgresFixture.SharedAsync()).SuperuserConnectionString);
        await using var left = new NpgsqlCommand(Left, server);
        _ = left.Parameters.AddWithValue("database", name);
        _ = left.Parameters.AddWithValue("gid", gid);
        Assert.Equal("0|0", await left.ExecuteScalarAsync(Token));
    }
}
