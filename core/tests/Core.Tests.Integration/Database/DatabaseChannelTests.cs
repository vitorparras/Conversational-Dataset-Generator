using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Tests.Integration.Database;

/// <summary>The built image, running: over the network it only takes encrypted connections, and the test clients reach it through one.</summary>
[Trait("Category", "Database")]
public sealed class DatabaseChannelTests
{
    [DatabaseFact]
    public async Task ServerRefusesAConnectionWithoutTls()
    {
        var database = await PostgresFixture.SharedAsync();
        var plain = new NpgsqlConnectionStringBuilder(database.AppConnectionString) { SslMode = SslMode.Disable, Pooling = false }.ConnectionString;

        var refusal = await Assert.ThrowsAsync<PostgresException>(async () => await (await Sql.OpenAsync(plain)).DisposeAsync());

        Assert.Equal(PostgresErrorCodes.InvalidAuthorizationSpecification, refusal.SqlState);
    }

    [DatabaseFact]
    public async Task ApplicationConnectionIsEncrypted()
    {
        var database = await PostgresFixture.SharedAsync();
        await using var connection = await Sql.OpenAsync(database.AppConnectionString);
        await using var command = new NpgsqlCommand("SELECT ssl FROM pg_stat_ssl WHERE pid = pg_backend_pid()", connection);

        var encrypted = await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);

        Assert.True(encrypted is true);
    }
}
