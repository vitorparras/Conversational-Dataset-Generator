using Core.Persistence.Custody;
using Core.Persistence.Ingestion;

namespace Core.Persistence.Tests.Ingestion;

/// <summary>The repeating of a write that met another writer (issue 75): only the collision is repeated, at most ten times in all, and the last answer is the one that comes back.</summary>
public sealed class BatchPaceTests
{
    private static readonly BatchResult Written = new() { Outcome = BatchOutcome.Opened, BatchId = 1 };
    private static readonly BatchResult Collided = new() { Outcome = BatchOutcome.NotRecorded, Refusal = CustodyRefusals.Conflict() };
    private static readonly BatchResult Refused = new() { Outcome = BatchOutcome.NotRecorded, Refusal = CustodyRefusals.ActorUnknown() };

    [Fact]
    public async Task AWriteThatAlwaysCollidesIsMadeTenTimesAndTheLastCollisionComesBack()
    {
        var made = 0;

        var result = await RetriedAsync(() => Count(ref made, Collided));

        Assert.Equal((10, true), (made, result.Collided));
    }

    [Fact]
    public async Task ARefusalThatIsNotACollisionIsNotRepeated()
    {
        var made = 0;

        var result = await RetriedAsync(() => Count(ref made, Refused));

        Assert.Equal((1, false, CustodyOutcome.ActorUnknown), (made, result.Collided, result.Refusal?.Outcome));
    }

    [Fact]
    public async Task TheWaitBetweenTwoAttemptsIsNeverShorterThanTheShortestWait()
    {
        var made = 0;
        var watch = System.Diagnostics.Stopwatch.StartNew();

        _ = await RetriedAsync(() => Count(ref made, made < 2 ? Collided : Written));
        watch.Stop();

        Assert.True(watch.ElapsedMilliseconds >= 15, $"Two waits of at least ten milliseconds took {watch.ElapsedMilliseconds} ms.");
    }

    [Fact]
    public void OnlyTheNotRecordedForAConflictIsACollision() =>
        Assert.Equal((false, false, true), (Written.Collided, Refused.Collided, Collided.Collided));

    private static Task<BatchResult> RetriedAsync(Func<BatchResult> answer) =>
        ConflictRetry.RunAsync(() => Task.FromResult(answer()), result => result.Collided, RetryPlan.OfTheChain(), TestContext.Current.CancellationToken);

    private static BatchResult Count(ref int made, BatchResult answer)
    {
        made++;
        return answer;
    }
}
