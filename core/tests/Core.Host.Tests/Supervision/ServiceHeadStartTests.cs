using Core.Host.Supervision;
using Core.Platform.Startup;

namespace Core.Host.Tests.Supervision;

/// <summary>
/// The folder check and the start of the service begin before the runner reaches them; the runner reads each result in its place, a failed folder never starts
/// the service, and a start abandoned because an earlier check failed has ended when the disposal returns.
/// </summary>
public sealed class ServiceHeadStartTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task TheServiceStartsBeforeTheRunnerAsksForIt()
    {
        var service = new Scripted("LanguageService", PassAsync);
        using var headStart = new ServiceHeadStart(service);

        _ = headStart.Begin(new Scripted("LanguageServiceFolder", PassAsync));

        var began = await Task.WhenAny(service.Started, Task.Delay(Limit, TestContext.Current.CancellationToken));

        Assert.Same(service.Started, began);
    }

    [Fact]
    public async Task TheRunnerReadsTheFolderAndThenTheServiceWithTheirOwnResults()
    {
        var exited = CheckResult.Failed("LanguageService", "o serviço encerrou com código 4 antes de responder", "LanguageService:ExecutablePath") with
        {
            Observed = "zqx-marker-reached",
        };
        var folder = new Scripted("LanguageServiceFolder", PassAsync);
        using var headStart = new ServiceHeadStart(new Scripted("LanguageService", (_, _) => Task.FromResult(exited)));

        var report = await new StartupRunner(headStart.Begin(folder), TimeProvider.System).RunAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["LanguageServiceFolder", "LanguageService"], report.Results.Select(result => result.Name));
        Assert.Same(exited, report.Results[1]);
        Assert.False(report.Ready);
    }

    [Fact]
    public async Task AFolderThatFailsNeverStartsTheService()
    {
        var service = new Scripted("LanguageService", PassAsync);
        var headStart = new ServiceHeadStart(service);

        var report = await new StartupRunner(headStart.Begin(new Scripted("LanguageServiceFolder", FailAsync)), TimeProvider.System)
            .RunAsync(TestContext.Current.CancellationToken);
        headStart.Dispose();

        Assert.Equal(CheckStatus.Failed, Assert.Single(report.Results).Status);
        Assert.False(service.Started.IsCompleted);
    }

    [Fact]
    public async Task AnEarlierCheckThatFailsLeavesNoStartRunningOnceDisposed()
    {
        var service = new Scripted("LanguageService", UntilAbandonedAsync);
        var headStart = new ServiceHeadStart(service);
        IStartupCheck[] checks = [new Scripted("MasterKey", FailAsync), .. headStart.Begin(new Scripted("LanguageServiceFolder", PassAsync))];
        await service.Started.WaitAsync(Limit, TestContext.Current.CancellationToken);

        var report = await new StartupRunner(checks, TimeProvider.System).RunAsync(TestContext.Current.CancellationToken);
        headStart.Dispose();

        Assert.Equal("MasterKey", Assert.Single(report.Results).Name);
        Assert.True(service.Ended);
    }

    private static Task<CheckResult> PassAsync(string name, CancellationToken cancellationToken) => Task.FromResult(CheckResult.Passed(name, "scripted", "scripted source"));

    private static Task<CheckResult> FailAsync(string name, CancellationToken cancellationToken) => Task.FromResult(CheckResult.Failed(name, "scripted", "scripted source"));

    /// <summary>A start that waits for health until it is abandoned, as one does while the model loads.</summary>
    private static async Task<CheckResult> UntilAbandonedAsync(string name, CancellationToken cancellationToken)
    {
        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        return CheckResult.Passed(name, "scripted", "scripted source");
    }

    /// <summary>A check that concludes as it was told, and records that it began and that it ended.</summary>
    private sealed class Scripted(string name, Func<string, CancellationToken, Task<CheckResult>> conclude) : IStartupCheck
    {
        private readonly TaskCompletionSource began = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public string Name => name;

        public Task Started => began.Task;

        public bool Ended { get; private set; }

        public async Task<CheckResult> RunAsync(CancellationToken cancellationToken)
        {
            began.SetResult();
            try
            {
                return await conclude(name, cancellationToken);
            }
            finally
            {
                Ended = true;
            }
        }
    }
}
