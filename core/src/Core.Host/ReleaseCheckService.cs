using Core.Export;
using Core.Host.Releasing;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Custody;
using Core.Persistence.Domains;
using Npgsql;

namespace Core.Host;

/// <summary>
/// Checks the requests to export in the background, the oldest of each domain at a time; with none waiting it waits <see cref="Pause"/>. The queue is the requests with no result, so what a stopped
/// process left is checked again when the next one starts. A failure of the database, of the key or of the chain is tried again, after a wait of that domain alone that grows; any other ends the
/// check, which says it could not be made. With no database it does nothing.
/// </summary>
internal sealed class ReleaseCheckService : BackgroundService
{
    /// <summary>How long the worker waits when no domain has a request for it.</summary>
    internal static readonly TimeSpan Pause = TimeSpan.FromSeconds(5);

    private readonly Parts? parts;
    private readonly TimeProvider time;
    private readonly ILoggerFactory loggers;
    private readonly ReleaseWaits waits;

    internal ReleaseCheckService(IServiceProvider host)
        : this(PartsOf(host), host.GetRequiredService<TimeProvider>(), host.GetRequiredService<ILoggerFactory>())
    {
    }

    internal ReleaseCheckService(Parts? parts, TimeProvider time, ILoggerFactory loggers) => (this.parts, this.time, this.loggers, waits) = (parts, time, loggers, new ReleaseWaits(time));

    private ILogger Logger => loggers.CreateLogger<ReleaseCheckService>();

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (parts is null)
        {
            return;
        }

        try
        {
            while (true)
            {
                var stepped = await RoundAsync(parts, stoppingToken).ConfigureAwait(false);
                await Task.Delay(stepped ? TimeSpan.Zero : Pause, time, stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The host is stopping: ending is not a failure.
        }
    }

    private static Parts? PartsOf(IServiceProvider host) =>
        host.GetRequiredService<ServiceProvider>().GetService<NpgsqlDataSource>() is { } source && host.GetService<ReleaseSelections>() is { } selections ? new Parts(source, selections) : null;

    /// <summary>One request of each domain that has some waiting; whether some was checked, so that the next round need not wait.</summary>
    private async Task<bool> RoundAsync(Parts work, CancellationToken cancellationToken)
    {
        try
        {
            var stepped = false;
            foreach (var domain in await new DomainListing(work.Source).ListAsync(cancellationToken).ConfigureAwait(false))
            {
                stepped |= await TryStepAsync(work, domain.Id, cancellationToken).ConfigureAwait(false);
            }

            return stepped;
        }
        catch (Exception failure) when (ServingFailure.CanReport(failure) && !cancellationToken.IsCancellationRequested)
        {
            Logger.ReleaseCheckDomainsUnread(failure.GetType().Name);
            return false;
        }
    }

    // A domain that fails does not keep the requests of the others waiting. Each try may record every reading in the chain again, so what does not pass is tried less and less.
    private async Task<bool> TryStepAsync(Parts work, int domainId, CancellationToken cancellationToken)
    {
        if (waits.Holds(domainId))
        {
            return false;
        }

        try
        {
            var request = await ExportChecks.OldestAsync(work.Source, domainId, cancellationToken).ConfigureAwait(false);
            if (request is null || await StepAsync(work, domainId, request, cancellationToken).ConfigureAwait(false))
            {
                waits.End(domainId);
                return request is not null;
            }
        }
        catch (Exception failure) when (ServingFailure.CanReport(failure) && !cancellationToken.IsCancellationRequested)
        {
            Logger.ReleaseCheckInterrupted(domainId, failure is NpgsqlException { SqlState: { } state } ? $"{failure.GetType().Name} {state}" : failure.GetType().Name);
        }

        waits.Lengthen(domainId);
        return false;
    }

    private async Task<bool> StepAsync(Parts work, int domainId, ExportToCheck request, CancellationToken cancellationToken)
    {
        if (await CheckAsync(work, domainId, request, cancellationToken).ConfigureAwait(false) is not { } check)
        {
            Logger.ReleaseCheckPutOff(request.Id, domainId);
            return false;
        }

        await ExportChecks.CloseAsync(work.Source, domainId, request.Id, check, cancellationToken).ConfigureAwait(false);
        Logger.ReleaseChecked(request.Id, domainId, check.Outcome);
        return true;
    }

    // Tried again for ever, a failure of the request itself would keep it, and every one after it, with no result.
    private async Task<ExportCheck?> CheckAsync(Parts work, int domainId, ExportToCheck request, CancellationToken cancellationToken)
    {
        try
        {
            var asked = new ExportSelection { Version = string.Empty, Digest = request.Digest };
            var ask = new ReleaseAsk(domainId, request.Campaign, new ExportRequest(request.Condition, request.LeavesOut), asked);
            return ReleaseCheck.Of(await work.Selections.GatherAsync(ask, cancellationToken).ConfigureAwait(false));
        }
        catch (Exception failure) when (ServingFailure.CanReport(failure) && failure is not (NpgsqlException or CustodyChainBrokenException or OperationCanceledException or IOException or TimeoutException))
        {
            Logger.ReleaseCheckFailed(request.Id, domainId, failure.GetType().Name);
            return new ExportCheck(ExportCheckOutcome.Unread);
        }
    }

    /// <summary>What the worker checks with: the database and what gathers the set of a request.</summary>
    internal sealed record Parts(NpgsqlDataSource Source, ReleaseSelections Selections);
}
