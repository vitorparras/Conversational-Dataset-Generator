using Core.Host.Supervision;
using Core.Persistence.Custody;

namespace Core.Host.Tests.Supervision;

/// <summary>
/// The core starts the language service again by itself (issue #1567): three attempts, 10 s, 1 min and 5 min after the service was lost or the attempt before ended, forgotten after an hour up, none
/// once the core is ending, each one told to the log and to the chain. The clock is the test's, so no wait is real.
/// </summary>
public sealed class ServiceRestarterTests
{
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan[] Waits = [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5)];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task DeadServiceIsRestarted()
    {
        await using var run = await RestarterRun.StartedAsync(StartOutcome.TimedOut, StartOutcome.Started);

        run.Lose();
        await run.WaitsAsync(Waits[0], Token);
        run.Clock.Advance(Waits[0] - Second);
        Assert.Empty(run.Attempts);
        run.Clock.Advance(Second);
        await run.WaitsAsync(Waits[1], Token);
        Assert.Equal([1], run.Attempts);
        run.Clock.Advance(Waits[1]);
        await run.ListensAsync(2, Token);

        Assert.Equal([1, 2], run.Attempts);
        Assert.Equal(0, run.Clock.Waiting);
    }

    [Fact]
    public async Task ThirdFailureStops()
    {
        await using var run = await RestarterRun.StartedAsync(StartOutcome.NotStarted, StartOutcome.ProcessExited, StartOutcome.TimedOut);

        run.Lose();
        await run.PassAsync(Waits, Token);
        await run.ListensAsync(2, Token);
        run.Clock.Advance(TimeSpan.FromDays(1));

        Assert.Equal([1, 2, 3], run.Attempts);
        Assert.Equal(0, run.Clock.Waiting);
        Assert.Contains("Error: O serviço de linguagem não será mais religado: as 3 tentativas foram usadas; reinicie o núcleo", run.Log.Lines);
    }

    [Fact]
    public async Task AnHourUpForgetsTheFailures()
    {
        await using var run = await RestarterRun.StartedAsync(StartOutcome.TimedOut, StartOutcome.Started, StartOutcome.Started);
        run.Lose();
        await run.PassAsync(Waits[..2], Token);
        await run.ListensAsync(2, Token);

        run.Clock.Advance(TimeSpan.FromHours(1));
        run.Lose();
        await run.PassAsync(Waits[..1], Token);
        await run.ListensAsync(3, Token);

        Assert.Equal([1, 2, 1], run.Attempts);
    }

    [Fact]
    public async Task LessThanAnHourUpKeepsTheAttemptsUsed()
    {
        await using var run = await RestarterRun.StartedAsync(StartOutcome.TimedOut, StartOutcome.Started, StartOutcome.Started);
        run.Lose();
        await run.PassAsync(Waits[..2], Token);
        await run.ListensAsync(2, Token);

        run.Clock.Advance(TimeSpan.FromHours(1) - Second);
        run.Lose();
        await run.PassAsync(Waits[2..], Token);
        await run.ListensAsync(3, Token);
        run.Lose();
        await run.ListensAsync(4, Token);

        Assert.Equal([1, 2, 3], run.Attempts);
        Assert.Equal(0, run.Clock.Waiting);
    }

    [Fact]
    public async Task SystemTimeSetBackDoesNotHideTheHourUp()
    {
        await using var run = await RestarterRun.StartedAsync(StartOutcome.TimedOut, StartOutcome.Started, StartOutcome.Started);
        run.Lose();
        await run.PassAsync(Waits[..2], Token);
        await run.ListensAsync(2, Token);

        run.Clock.CorrectSystemTime(TimeSpan.FromMinutes(-30));
        run.Clock.Advance(TimeSpan.FromHours(1));
        run.Lose();
        await run.PassAsync(Waits[..1], Token);
        await run.ListensAsync(3, Token);

        Assert.Equal([1, 2, 1], run.Attempts);
    }

    [Fact]
    public async Task SystemTimeSetForwardDoesNotCountAsTimeUp()
    {
        await using var run = await RestarterRun.StartedAsync(StartOutcome.TimedOut, StartOutcome.Started, StartOutcome.Started);
        run.Lose();
        await run.PassAsync(Waits[..2], Token);
        await run.ListensAsync(2, Token);

        run.Clock.CorrectSystemTime(TimeSpan.FromMinutes(30));
        run.Clock.Advance(TimeSpan.FromHours(1) - Second);
        run.Lose();
        await run.PassAsync(Waits[2..], Token);
        await run.ListensAsync(3, Token);

        Assert.Equal([1, 2, 3], run.Attempts);
    }

    [Fact]
    public async Task StoppingTheCoreDoesNotRestart()
    {
        await using var run = await RestarterRun.StartedAsync(StartOutcome.Started);
        run.Lose();
        await run.WaitsAsync(Waits[0], Token);

        await run.BeginStoppingAsync(Token);
        run.Clock.Advance(Waits[0]);

        Assert.Empty(run.Attempts);
        Assert.Empty(run.Chain);
    }

    [Fact]
    public async Task ServiceLostAfterTheCoreBeganToStopIsNotRestarted()
    {
        await using var run = await RestarterRun.StartedAsync(StartOutcome.Started);

        await run.BeginStoppingAsync(Token);
        run.Lose();

        Assert.Equal(0, run.Clock.Waiting);
        Assert.Empty(run.Attempts);
    }

    [Fact]
    public async Task EachAttemptIsRecorded()
    {
        await using var run = await RestarterRun.StartedAsync(StartOutcome.TimedOut, StartOutcome.Started);

        run.Lose();
        await run.PassAsync(Waits[..2], Token);
        await run.ListensAsync(2, Token);

        Assert.Equal(
            [(1L, CustodyStep.LanguageServiceNotRestarted), (2L, CustodyStep.LanguageServiceRestarted)],
            run.Chain.Select(recorded => (recorded.Item.Id, recorded.Step)));
        Assert.Equal(
            ["Error: Religação do serviço de linguagem, tentativa 1 de 3: TimedOut", "Information: Religação do serviço de linguagem, tentativa 2 de 3: Started"],
            run.Log.Lines);
    }

    [Fact]
    public async Task ChainThatRefusesOrFailsIsToldInTheLogAndTheNextAttemptStillComes()
    {
        await using var run = await RestarterRun.StartedAsync(StartOutcome.TimedOut, StartOutcome.TimedOut, StartOutcome.Started);
        run.Answers.Enqueue(() => new CustodyResult { Outcome = CustodyOutcome.PassedAfterFailure });
        run.Answers.Enqueue(() => throw new TimeoutException("ZQX-FAILED"));

        run.Lose();
        await run.PassAsync(Waits, Token);
        await run.ListensAsync(2, Token);

        Assert.Equal([1, 2, 3], run.Attempts);
        Assert.Contains("Error: A tentativa 1 de religar o serviço de linguagem não foi gravada na cadeia: PassedAfterFailure", run.Log.Lines);
        Assert.Contains("Error: A tentativa 2 de religar o serviço de linguagem não foi gravada na cadeia: TimeoutException", run.Log.Lines);
        Assert.Equal(3L, Assert.Single(run.Chain).Item.Id);
    }

    [Fact]
    public async Task HowEachLossEndedIsTold()
    {
        await using var run = await RestarterRun.StartedAsync(StartOutcome.TimedOut, StartOutcome.Started, StartOutcome.TimedOut);
        var lost = run.Clock.GetUtcNow();
        run.Lose();
        await run.PassAsync(Waits[..2], Token);
        await run.ListensAsync(2, Token);
        var back = run.Clock.GetUtcNow();
        var first = run.Told;
        run.Clock.Advance(Second);

        run.Lose();
        await run.PassAsync(Waits[2..], Token);
        await run.ListensAsync(3, Token);

        Assert.Equal([new LastRestart(lost, back, 2)], first);
        Assert.Equal([.. first, new LastRestart(back + Second, null, 3)], run.Told);
    }

    [Fact]
    public async Task AttemptThatBreaksCountsAsOneThatDidNotWork()
    {
        await using var run = await RestarterRun.StartedAsync(null, StartOutcome.Started);

        run.Lose();
        await run.PassAsync(Waits[..2], Token);
        await run.ListensAsync(2, Token);

        Assert.Equal([CustodyStep.LanguageServiceNotRestarted, CustodyStep.LanguageServiceRestarted], run.Chain.Select(recorded => recorded.Step));
        Assert.Contains("Error: A tentativa 1 de religar o serviço de linguagem parou por uma falha: IOException", run.Log.Lines);
    }

    [Fact]
    public async Task AttemptThatBreaksWhileTheCoreStopsEndsTheRestarterWithoutAFailure()
    {
        await using var run = await RestarterRun.StartedAsync((StartOutcome?)null);
        run.StopsDuringTheAttempt = true;

        run.Lose();
        await run.PassAsync(Waits[..1], Token);
        await run.EndsAsync(Token);

        Assert.Equal([1], run.Attempts);
        Assert.Equal(CustodyStep.LanguageServiceNotRestarted, Assert.Single(run.Chain).Step);
    }
}
