using System.Collections.Concurrent;
using System.Threading.Channels;
using Core.Host.Supervision;
using Core.Persistence.Custody;
using Microsoft.Extensions.Logging;

namespace Core.Host.Tests.Supervision;

/// <summary>The restarter over a service that is lost when the test says so and attempts that end as the test declares, with the clock of the test; null is an attempt that breaks.</summary>
internal sealed class RestarterRun : IAsyncDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private readonly Channel<bool> losses = Channel.CreateUnbounded<bool>();
    private readonly CancellationTokenSource stopping = new();
    private readonly ConcurrentQueue<StartOutcome?> outcomes;
    private readonly ConcurrentQueue<int> attempts = new();
    private readonly ConcurrentQueue<CustodyEvent> chain = new();
    private readonly ConcurrentQueue<LastRestart> told = new();
    private readonly LoggerFactory loggers;
    private readonly ServiceRestarter restarter;
    private int listened;

    private RestarterRun(StartOutcome?[] ends)
    {
        outcomes = new(ends);
        loggers = new([Log]);
        restarter = new(new RestartPlan(LostAsync, RestartAsync, AppendAsync, told.Enqueue, stopping.Token), Clock, loggers);
    }

    public ManualClock Clock { get; } = new();

    public RecordedLog Log { get; } = new();

    /// <summary>What the chain answers, in order; with none left it takes the event.</summary>
    public ConcurrentQueue<Func<CustodyResult>> Answers { get; } = new();

    /// <summary>Whether the core begins to stop while an attempt runs.</summary>
    public bool StopsDuringTheAttempt { get; set; }

    /// <summary>The number of each attempt made.</summary>
    public IReadOnlyList<int> Attempts => [.. attempts];

    /// <summary>The events the chain took.</summary>
    public IReadOnlyList<CustodyEvent> Chain => [.. chain];

    /// <summary>How each loss was told to have ended.</summary>
    public IReadOnlyList<LastRestart> Told => [.. told];

    public static async Task<RestarterRun> StartedAsync(params StartOutcome?[] ends)
    {
        var run = new RestarterRun(ends);
        await run.restarter.StartAsync(TestContext.Current.CancellationToken);
        await run.ListensAsync(1, TestContext.Current.CancellationToken);
        return run;
    }

    /// <summary>The process of the service ends.</summary>
    public void Lose() => Assert.True(losses.Writer.TryWrite(true));

    /// <summary>Waits until the restarter waits exactly that long.</summary>
    public async Task WaitsAsync(TimeSpan wait, CancellationToken cancellationToken)
    {
        await UntilAsync(() => Clock.NextDue is not null, cancellationToken);
        Assert.Equal(wait, Clock.NextDue);
    }

    /// <summary>Waits until the restarter has asked for a loss that many times, which is when it is done with the one before.</summary>
    public Task ListensAsync(int times, CancellationToken cancellationToken) => UntilAsync(() => Volatile.Read(ref listened) == times, cancellationToken);

    /// <summary>Lets each of the waits pass, in order.</summary>
    public async Task PassAsync(TimeSpan[] waits, CancellationToken cancellationToken)
    {
        foreach (var wait in waits)
        {
            await WaitsAsync(wait, cancellationToken);
            Clock.Advance(wait);
        }
    }

    /// <summary>Waits until the restarter ends; a failure that ended it reaches the test.</summary>
    public Task EndsAsync(CancellationToken cancellationToken) => restarter.ExecuteTask!.WaitAsync(Patience, cancellationToken);

    /// <summary>The core begins to stop, before its services are told to; the restarter ends by that alone.</summary>
    public async Task BeginStoppingAsync(CancellationToken cancellationToken)
    {
        await stopping.CancelAsync();
        await EndsAsync(cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await restarter.StopAsync(CancellationToken.None);
        restarter.Dispose();
        stopping.Dispose();
        loggers.Dispose();
    }

    private static async Task UntilAsync(Func<bool> reached, CancellationToken cancellationToken) =>
        Assert.True(await Poll.UntilAsync(() => Task.FromResult(reached()), Patience, cancellationToken), "the restarter did not get there");

    private async Task LostAsync(CancellationToken cancellationToken)
    {
        _ = Interlocked.Increment(ref listened);
        _ = await losses.Reader.ReadAsync(cancellationToken);
    }

    private Task<StartOutcome> RestartAsync(int attempt, CancellationToken cancellationToken)
    {
        attempts.Enqueue(attempt);
        if (StopsDuringTheAttempt)
        {
            stopping.Cancel();
        }

        Assert.True(outcomes.TryDequeue(out var end), "an attempt more than the test declared");
        return end is { } outcome ? Task.FromResult(outcome) : throw new IOException("ZQX-BROKEN");
    }

    private Task<CustodyResult> AppendAsync(CustodyEvent custodyEvent, CancellationToken cancellationToken)
    {
        if (Answers.TryDequeue(out var answer))
        {
            return Task.FromResult(answer());
        }

        chain.Enqueue(custodyEvent);
        return Task.FromResult(new CustodyResult { Outcome = CustodyOutcome.Appended });
    }
}
