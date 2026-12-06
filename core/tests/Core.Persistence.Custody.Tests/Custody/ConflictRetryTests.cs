using Core.Persistence.Custody;

namespace Core.Persistence.Tests.Custody;

/// <summary>The one repeating of an attempt that met another writer: only the conflict is repeated, up to the attempts given, with the wait given between two; the last answer comes back.</summary>
public sealed class ConflictRetryTests
{
    private const string Landed = "gravado";
    private const string Conflicted = "conflito";
    private const string Refused = "recusado";

    [Fact]
    public async Task AnAttemptThatLandsAtOnceIsMadeOnceWithoutWaiting()
    {
        var run = new Run(Landed);

        var result = await run.RetriedAsync(3);

        Assert.Equal((Landed, 1, 0), (result, run.Made, run.Waited));
    }

    [Fact]
    public async Task AnAttemptThatConflictsTwiceAndThenLandsIsMadeThreeTimesWithAWaitBeforeEachRepetition()
    {
        var run = new Run(Conflicted, Conflicted, Landed);

        var result = await run.RetriedAsync(3);

        Assert.Equal((Landed, 3, 2), (result, run.Made, run.Waited));
    }

    [Fact]
    public async Task AnAttemptThatAlwaysConflictsIsMadeAsManyTimesAsGivenAndTheLastConflictComesBack()
    {
        var run = new Run(Conflicted, Conflicted, Conflicted, Conflicted, Conflicted, Landed);

        var result = await run.RetriedAsync(5);

        Assert.Equal((Conflicted, 5, 4), (result, run.Made, run.Waited));
    }

    [Fact]
    public async Task AnAnswerThatIsNotAConflictIsNotRepeated()
    {
        var run = new Run(Refused, Landed);

        var result = await run.RetriedAsync(3);

        Assert.Equal((Refused, 1, 0), (result, run.Made, run.Waited));
    }

    [Fact]
    public async Task OneAttemptInAllIsNeverRepeated()
    {
        var run = new Run(Conflicted, Landed);

        var result = await run.RetriedAsync(1);

        Assert.Equal((Conflicted, 1, 0), (result, run.Made, run.Waited));
    }

    [Fact]
    public async Task TheWaitFollowsTheCancellationOfTheCallerAndNoAttemptIsMadeAfterIt()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        var made = 0;
        var plan = new RetryPlan(3, token => Task.Delay(TimeSpan.FromMilliseconds(1), token));

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => ConflictRetry.RunAsync(() => Task.FromResult(++made), _ => true, plan, cancelled.Token));

        Assert.Equal(1, made);
    }

    [Fact]
    public async Task APlanWithNoAttemptIsRefusedBeforeAnyAttempt()
    {
        var run = new Run(Landed);

        _ = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => run.RetriedAsync(0));

        Assert.Equal(0, run.Made);
    }

    [Theory]
    [InlineData("attempt")]
    [InlineData("conflicted")]
    [InlineData("plan")]
    public async Task AMissingArgumentIsRefusedByItsName(string missing)
    {
        var plan = new RetryPlan(3, _ => Task.CompletedTask);

        var refusal = await Assert.ThrowsAsync<ArgumentNullException>(() => ConflictRetry.RunAsync<string>(
            missing == "attempt" ? null! : () => Task.FromResult(Landed),
            missing == "conflicted" ? null! : answer => answer == Conflicted,
            missing == "plan" ? null! : plan,
            TestContext.Current.CancellationToken));

        Assert.Equal(missing, refusal.ParamName);
    }

    /// <summary>Answers in order the answers given, counting the attempts and the waits.</summary>
    private sealed class Run(params string[] answers)
    {
        internal int Made { get; private set; }

        internal int Waited { get; private set; }

        internal Task<string> RetriedAsync(int attempts) =>
            ConflictRetry.RunAsync(
                () => Task.FromResult(answers[Made++]),
                answer => answer == Conflicted,
                new RetryPlan(attempts, _ => Task.FromResult(++Waited)),
                TestContext.Current.CancellationToken);
    }
}
