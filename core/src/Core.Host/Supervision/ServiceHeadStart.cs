using Core.Platform.Startup;

namespace Core.Host.Supervision;

/// <summary>
/// Begins the check of the language service folder and, once it passed, the start of the service, ahead of the checks listed before them, so the model loads
/// while those run; the runner still reads both results in their own place, and the service never launches from a folder that failed. Disposed, it abandons a
/// start still waiting and returns only once that start has ended, so no process outlives a launch whose earlier check failed.
/// </summary>
/// <param name="service">The check that starts the service and waits for its health.</param>
internal sealed class ServiceHeadStart(IStartupCheck service) : IDisposable
{
    private readonly CancellationTokenSource abandon = new();
    private Task<CheckResult[]>? begun;

    /// <summary>Begins both and returns the checks that wait for their results, the folder's first.</summary>
    /// <param name="folder">The check of the folder the service launches from.</param>
    internal IStartupCheck[] Begin(IStartupCheck folder)
    {
        var token = abandon.Token;
        var results = Task.Run(() => BothAsync(folder, token), CancellationToken.None);
        begun = results;
        return [new Awaited(folder.Name, results, 0), new Awaited(service.Name, results, 1)];
    }

    /// <summary>Abandons a start still waiting and returns once it has ended; synchronous like the supervisor's own end, which also waits for its process.</summary>
    public void Dispose()
    {
        abandon.Cancel();
        try
        {
            begun?.Wait(CancellationToken.None);
        }
        catch (AggregateException abandoned) when (abandoned.InnerExceptions.All(inner => inner is OperationCanceledException))
        {
            // The start was abandoned, and the supervisor ended the process it had launched before the wait returned.
        }

        abandon.Dispose();
    }

    private async Task<CheckResult[]> BothAsync(IStartupCheck folder, CancellationToken cancellationToken)
    {
        var folderResult = await folder.RunAsync(cancellationToken);
        return folderResult.Status == CheckStatus.Failed ? [folderResult] : [folderResult, await service.RunAsync(cancellationToken)];
    }

    /// <summary>A check whose result was begun elsewhere; the runner stops at a failed folder, so the service's is read only after a folder that passed.</summary>
    private sealed class Awaited(string name, Task<CheckResult[]> results, int index) : IStartupCheck
    {
        public string Name => name;

        public async Task<CheckResult> RunAsync(CancellationToken cancellationToken) => (await results.WaitAsync(cancellationToken))[index];
    }
}
