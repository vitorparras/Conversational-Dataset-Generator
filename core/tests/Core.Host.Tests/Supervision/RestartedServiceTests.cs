using Core.Host.Supervision;

namespace Core.Host.Tests.Supervision;

/// <summary>The restarter of the root over the real supervisor and watch: a service whose process is killed comes back in another process, with only the wait before the attempt on the clock of the test.</summary>
[Trait("Category", "RealService")]
public sealed class RestartedServiceTests : IDisposable
{
    private readonly SupervisionHarness harness = new();
    private readonly ServiceProcessWatch watch = new();
    private readonly ManualClock clock = new();
    private readonly RecordedLog log = new();

    [Fact]
    public async Task KilledServiceComesBackInAnotherProcess()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var supervisor = await harness.StartedSupervisorAsync(watch, cancellationToken);
        var killed = supervisor.ProcessId!.Value;
        await using var root = await RestarterRoot.WithAsync(watch, supervisor, clock, log);
        using var restarter = ServiceRestarter.Of(root, RestarterRoot.Values);
        await restarter.StartAsync(cancellationToken);

        var lost = clock.GetUtcNow();
        StandInService.Kill(killed);
        await ReachesAsync(() => clock.Waiting == 1, "the loss did not reach the restarter");
        Assert.Equal((ServiceState.Unavailable, null), (watch.State, watch.Attempt));
        clock.Advance(TimeSpan.FromSeconds(10));
        await ReachesAsync(() => watch.Attempt == 1, "the attempt was not said while it ran");
        await ReachesAsync(() => log.Lines.Count == 2, "the attempt did not end");
        await restarter.StopAsync(cancellationToken);

        Assert.Equal((ServiceState.Available, null), (watch.State, watch.Attempt));
        Assert.Equal(new LastRestart(lost, lost + TimeSpan.FromSeconds(10), 1), watch.LastRestart);
        Assert.NotEqual(killed, supervisor.ProcessId);
        Assert.Equal(
            [
                "Information: Religação do serviço de linguagem, tentativa 1 de 3: Started",
                "Error: A tentativa 1 de religar o serviço de linguagem não foi gravada na cadeia: ObjectDisposedException",
            ],
            log.Lines);
    }

    public void Dispose()
    {
        harness.Dispose();
        log.Dispose();
    }

    private static async Task ReachesAsync(Func<bool> reached, string otherwise) =>
        Assert.True(await Poll.UntilAsync(() => Task.FromResult(reached()), SupervisionHarness.Timeout, TestContext.Current.CancellationToken), otherwise);
}
