using Core.Host.Supervision;
using Microsoft.Extensions.Logging.Abstractions;

namespace Core.Host.Tests.Supervision;

/// <summary>The restarter over the real supervisor and watch: a service whose process is killed comes back in another process, with only the wait before the attempt on the clock of the test.</summary>
[Trait("Category", "RealService")]
public sealed class RestartedServiceTests : IDisposable
{
    private readonly SupervisionHarness harness = new();
    private readonly ServiceProcessWatch watch = new();
    private readonly ManualClock clock = new();

    [Fact]
    public async Task KilledServiceComesBackInAnotherProcess()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var supervisor = await harness.StartedSupervisorAsync(watch, cancellationToken);
        var killed = supervisor.ProcessId!.Value;
        int? said = null;
        var plan = new RestartPlan(
            watch.LostAsync,
            async (attempt, token) =>
            {
                var restart = supervisor.RestartAsync(new RestartRequest(RestartRequester.Core, Guid.NewGuid(), attempt), SupervisionHarness.Timeout, token);
                said = watch.Attempt;
                return await restart;
            },
            AppendAsync: null,
            CancellationToken.None);
        using var restarter = new ServiceRestarter(plan, clock, NullLogger<ServiceRestarter>.Instance);
        await restarter.StartAsync(cancellationToken);

        StandInService.Kill(killed);
        Assert.True(await Poll.UntilAsync(() => Task.FromResult(clock.Waiting == 1), Poll.LossLimit, cancellationToken), "the loss did not reach the restarter");
        Assert.Equal(ServiceState.Unavailable, watch.State);
        clock.Advance(TimeSpan.FromSeconds(10));
        Assert.True(await Poll.UntilAsync(() => Task.FromResult(watch.State == ServiceState.Available), SupervisionHarness.Timeout, cancellationToken), "the service did not come back");
        await restarter.StopAsync(cancellationToken);

        Assert.NotEqual(killed, supervisor.ProcessId);
        Assert.Equal(1, said);
        Assert.Null(watch.Attempt);
    }

    public void Dispose() => harness.Dispose();
}
