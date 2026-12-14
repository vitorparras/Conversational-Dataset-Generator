using Core.Persistence.Custody;
using Npgsql;

namespace Core.Persistence.Tests.Custody;

/// <summary>
/// The registry of the custodians refuses, before any connection, a missing source and a guard that is neither of the two (#1308), and the event of a declaration refuses a
/// declaration that is no number. The source points at a port nobody listens on, so a guard that let the call through would not be refused as a guard.
/// </summary>
public sealed class CustodianRegistryGuardTests : IAsyncDisposable
{
    private readonly NpgsqlDataSource unreached = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Timeout=1");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void RegistryWithoutASourceIsRefused() =>
        Assert.Equal("dataSource", Assert.Throws<ArgumentNullException>(() => new CustodianRegistry(null!)).ParamName);

    [Fact]
    public async Task GuardThatIsNeitherTheKeyNorTheDatabaseIsRefused() =>
        Assert.Equal("role", (await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => new CustodianRegistry(unreached).DeclareAsync((CustodianRole)9, 1, Token))).ParamName);

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void DeclarationThatIsNoNumberIsRefusedByItsParameter(long custodianId) =>
        Assert.Equal("custodianId", Assert.Throws<ArgumentOutOfRangeException>(() => CustodyEvent.CustodianDeclared(custodianId, "key")).ParamName);

    public ValueTask DisposeAsync() => unreached.DisposeAsync();
}
