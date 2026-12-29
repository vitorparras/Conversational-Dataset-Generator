using Core.Persistence.Custody.Tampering;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>What is missing or is not a protocol number on the way into the record of a tampering is refused before any connection opens.</summary>
public sealed class TamperingArgumentTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void RecordsNeedTheDatabaseAndTheClock()
    {
        using var dataSource = Unreachable();

        Assert.Equal(
            ["dataSource", "time"],
            [
                Assert.Throws<ArgumentNullException>(() => new TamperingRecords(null!, TimeProvider.System)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new TamperingRecords(dataSource, null!)).ParamName,
            ]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("zqx um texto")]
    public async Task DocumentThatIsNotAProtocolNumberIsNotWritten(string? document)
    {
        using var dataSource = Unreachable();
        var records = new TamperingRecords(dataSource, TimeProvider.System);

        Assert.Equal(TamperingOutcome.NotADocument, await records.RecordAsync(1, document, Token));
        Assert.Equal(TamperingOutcome.NotADocument, await records.DecideAsync(1, 3, 1, document, Token));
    }

    private static NpgsqlDataSource Unreachable() => NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Database=zqx");
}
