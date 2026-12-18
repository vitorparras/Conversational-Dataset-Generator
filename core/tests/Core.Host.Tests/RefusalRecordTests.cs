using Core.Host.Endpoints;
using Core.Persistence.Custody.Chain;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace Core.Host.Tests;

/// <summary>The minute of a refusal stays marked only when the chain took the refusal: one the chain did not take lets the next of the same person, route and reason go to it.</summary>
public sealed class RefusalRecordTests
{
    private const string Route = "/esvaziamento";

    [Fact]
    public async Task ARefusalTheChainDidNotTakeLeavesItsMinuteOpen()
    {
        await using var source = NpgsqlDataSource.Create(UnreachableDatabase.ConnectionString);
        var clock = new ManualClock();
        var minute = new RefusalMinute();
        var record = new RefusalRecord(new CustodyChain(source), minute, clock);

        _ = await Assert.ThrowsAnyAsync<NpgsqlException>(() => record.RecordAsync(1, AccessRefusal.NotReached, Route, NullLogger.Instance));

        Assert.True(await minute.AdmitsAsync(1, Route, AccessRefusal.NotReached, clock.GetUtcNow(), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ARefusalThatWaitsOnAWritingThatNeverEndsGivesUpAtTheDeadlineWithoutTheChain()
    {
        await using var source = NpgsqlDataSource.Create(UnreachableDatabase.ConnectionString);
        var clock = new ManualClock();
        var minute = new RefusalMinute();
        var record = new RefusalRecord(new CustodyChain(source), minute, clock);
        _ = await minute.AdmitsAsync(1, Route, AccessRefusal.NotReached, clock.GetUtcNow(), TestContext.Current.CancellationToken);

        var recording = record.RecordAsync(1, AccessRefusal.NotReached, Route, NullLogger.Instance);
        var (endedBeforeTheDeadline, deadlinesOnTheClock) = (recording.IsCompleted, clock.Waiting);
        clock.Advance(RefusalRecord.WaitLimit);

        // The chain cannot be reached: a refusal that tried it would end in the error of the database, as the test above shows.
        var reachedTheChain = await Record.ExceptionAsync(() => recording);
        Assert.Equal((false, 1, (Exception?)null), (endedBeforeTheDeadline, deadlinesOnTheClock, reachedTheChain));
    }
}
