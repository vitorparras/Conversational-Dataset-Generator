using Core.Export;
using Core.Host.Releasing;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Custody;
using Core.Persistence.Domains;
using Npgsql;

namespace Core.Host;

/// <summary>
/// Checks the requests to export and makes their productions in the background, the oldest of each domain at a time; with none waiting it waits <see cref="Pause"/>. The queue is the requests with
/// no result and the productions that have not ended, so what a stopped process left is made again from the start when the next one starts. A failure of the database, of the key or of the chain is
/// tried again, after a wait of that domain and of that work alone that grows; any other ends the check, which says it could not be made. With no database it does nothing.
/// </summary>
internal sealed class ReleaseCheckService : BackgroundService
{
    /// <summary>How long the worker waits when no domain has a request for it.</summary>
    internal static readonly TimeSpan Pause = TimeSpan.FromSeconds(5);

    private readonly Parts? parts;
    private readonly TimeProvider time;
    private readonly ILoggerFactory loggers;
    private readonly ReleaseWaits checks;
    private readonly ReleaseWaits productions;

    internal ReleaseCheckService(IServiceProvider host)
        : this(PartsOf(host), host.GetRequiredService<TimeProvider>(), host.GetRequiredService<ILoggerFactory>())
    {
    }

    internal ReleaseCheckService(Parts? parts, TimeProvider time, ILoggerFactory loggers) =>
        (this.parts, this.time, this.loggers, checks, productions) = (parts, time, loggers, new ReleaseWaits(time), new ReleaseWaits(time));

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
        host.GetRequiredService<ServiceProvider>().GetService<NpgsqlDataSource>() is { } source && host.GetService<ReleaseSelections>() is { } selections
            ? new Parts(source, selections) { Production = host.GetService<ReleaseProduction>() }
            : null;

    /// <summary>One request and one production of each domain that has some waiting; whether some ended, so that the next round need not wait.</summary>
    private async Task<bool> RoundAsync(Parts work, CancellationToken cancellationToken)
    {
        try
        {
            var stepped = false;
            foreach (var domainId in (await new DomainListing(work.Source).ListAsync(cancellationToken).ConfigureAwait(false)).Select(domain => domain.Id))
            {
                stepped |= await TryStepAsync(checks, domainId, () => StepAsync(work, domainId, cancellationToken), Logger.ReleaseCheckInterrupted, cancellationToken).ConfigureAwait(false);
                if (work.Production is { } production)
                {
                    stepped |= await TryStepAsync(productions, domainId, () => production.StepAsync(domainId, cancellationToken), Logger.ReleaseProductionInterrupted, cancellationToken).ConfigureAwait(false);
                }
            }

            return stepped;
        }
        catch (Exception failure) when (ServingFailure.CanReport(failure) && !cancellationToken.IsCancellationRequested)
        {
            Logger.ReleaseCheckDomainsUnread(TypeOf(failure));
            return false;
        }
    }

    /// <summary>The type of the failure, with the code of the database when it, or what caused it, gives one, and never its message.</summary>
    internal static string TypeOf(Exception failure) => StateOf(failure) is { } state ? $"{failure.GetType().Name} {state}" : failure.GetType().Name;

    private static string? StateOf(Exception? failure) => failure is null or NpgsqlException { SqlState: not null } ? (failure as NpgsqlException)?.SqlState : StateOf(failure.InnerException);

    // A domain that fails does not keep the requests of the others waiting, nor its checks its productions. Each try may record every reading in the chain again, so what does not pass is tried less and less.
    private static async Task<bool> TryStepAsync(ReleaseWaits waits, int domainId, Func<Task<bool?>> step, Action<int, string> interrupted, CancellationToken cancellationToken)
    {
        if (waits.Holds(domainId))
        {
            return false;
        }

        try
        {
            var ended = await step().ConfigureAwait(false);
            if (ended is not false)
            {
                waits.End(domainId);
                return ended is true;
            }
        }
        catch (Exception failure) when (ServingFailure.CanReport(failure) && !cancellationToken.IsCancellationRequested)
        {
            interrupted(domainId, TypeOf(failure));
        }

        waits.Lengthen(domainId);
        return false;
    }

    /// <summary>Checks the oldest request of the domain, and says whether the check ended; none when there is none to check.</summary>
    private async Task<bool?> StepAsync(Parts work, int domainId, CancellationToken cancellationToken)
    {
        if (await ExportChecks.OldestAsync(work.Source, domainId, cancellationToken).ConfigureAwait(false) is not { } request)
        {
            return null;
        }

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
        catch (Exception failure) when (ServingFailure.CanReport(failure) && !MayPass(failure))
        {
            Logger.ReleaseCheckFailed(request.Id, domainId, TypeOf(failure));
            return new ExportCheck(ExportCheckOutcome.Unread);
        }
    }

    // What the database, the disk or the chain failed at may pass; anything else is of the request itself.
    internal static bool MayPass(Exception failure) => failure
        is NpgsqlException or InvalidOperationException { InnerException: NpgsqlException or IOException }
        or CustodyChainBrokenException or OperationCanceledException or IOException or TimeoutException;

    /// <summary>What the worker works with: the database and what gathers the set of a request.</summary>
    internal sealed record Parts(NpgsqlDataSource Source, ReleaseSelections Selections)
    {
        /// <summary>What makes the productions; none leaves them waiting.</summary>
        internal ReleaseProduction? Production { get; init; }
    }
}
