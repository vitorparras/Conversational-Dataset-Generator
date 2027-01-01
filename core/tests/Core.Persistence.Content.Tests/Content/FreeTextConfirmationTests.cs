using Core.Persistence.Content;
using Core.Persistence.Custody;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>The writing that confirms a free text is made again only when it met another writer of the chain, and says nothing was written when every attempt met one.</summary>
public sealed class FreeTextConfirmationTests
{
    private const int Written = 7;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(PostgresErrorCodes.UniqueViolation, "custody_event")]
    [InlineData(PostgresErrorCodes.SerializationFailure, null)]
    [InlineData(PostgresErrorCodes.DeadlockDetected, null)]
    public async Task WritingThatMetAnotherWriterIsMadeAgain(string sqlState, string? table)
    {
        var made = 0;

        var written = await FreeTextConfirmation.WritingAsync(() => ++made == 1 ? throw Refusal(sqlState, table) : Task.FromResult(Written), Token);

        Assert.Equal((Written, 2), (written, made));
    }

    [Theory]
    [InlineData(PostgresErrorCodes.UniqueViolation, "domain")]
    [InlineData(PostgresErrorCodes.CheckViolation, "custody_event")]
    public async Task AnotherRefusalReachesWhoAskedAtTheFirstAttempt(string sqlState, string table)
    {
        var made = 0;
        var refusal = Refusal(sqlState, table);

        Task<int> RefusedAsync()
        {
            made++;
            throw refusal;
        }

        Assert.Same(refusal, await Assert.ThrowsAsync<PostgresException>(() => FreeTextConfirmation.WritingAsync(RefusedAsync, Token)));
        Assert.Equal(1, made);
    }

    [Fact]
    public async Task WritingThatAlwaysMeetsAnotherWriterSaysNothingWasWritten()
    {
        var made = 0;

        Task<int> RefusedAsync()
        {
            made++;
            throw Refusal(PostgresErrorCodes.SerializationFailure, null);
        }

        var broken = await Assert.ThrowsAsync<CustodyChainBrokenException>(() => FreeTextConfirmation.WritingAsync(RefusedAsync, Token));

        Assert.Equal("O registro do texto não entrou na cadeia de custódia; nada foi gravado.", broken.Message);
        Assert.Equal(RetryPlan.ChainAttempts, made);
    }

    private static PostgresException Refusal(string sqlState, string? table) => new("zqx", "ERROR", "ERROR", sqlState, tableName: table);
}
