using Core.Persistence.Content.Glossary;
using Core.Persistence.Domains;
using Core.Platform.Keys;
using Npgsql;

namespace Core.Host;

/// <summary>
/// Checks the entries of the glossary in the background, one entry of each domain at a time and a step of it per round; with no entry waiting in any domain it waits <see cref="Pause"/>. The queue
/// is in the database, so what a stopped process left goes on when the next one starts. A failure is told in the log by its type, and the domain is tried again after <see cref="Pause"/>, even while the others go on. With no database it does nothing.
/// </summary>
internal sealed class GlossaryCheckService : BackgroundService
{
    /// <summary>How long the worker waits when no domain has an entry for it, and how long a domain that failed waits to be tried again.</summary>
    internal static readonly TimeSpan Pause = TimeSpan.FromSeconds(5);

    private readonly Parts? parts;
    private readonly TimeProvider time;
    private readonly ILoggerFactory loggers;
    private readonly GlossaryCheckStops stops;

    internal GlossaryCheckService(IServiceProvider host)
        : this(PartsOf(host), host.GetRequiredService<TimeProvider>(), host.GetRequiredService<ILoggerFactory>(), host.GetRequiredService<GlossaryCheckStops>())
    {
    }

    internal GlossaryCheckService(Parts? parts, TimeProvider time, ILoggerFactory loggers, GlossaryCheckStops stops) =>
        (this.parts, this.time, this.loggers, this.stops) = (parts, time, loggers, stops);

    private ILogger Logger => loggers.CreateLogger<GlossaryCheckService>();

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

    private static Parts? PartsOf(IServiceProvider host)
    {
        var startup = host.GetRequiredService<ServiceProvider>();
        return startup.GetService<NpgsqlDataSource>() is { } source ? new Parts(source, startup.GetRequiredService<IMasterKeySource>()) : null;
    }

    /// <summary>One step in each domain that has an entry waiting; whether some step was made, so that the next round need not wait.</summary>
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
            Logger.GlossaryDomainsUnread(failure.GetType().Name);
            return false;
        }
    }

    // A domain that fails does not keep the entries of the others waiting.
    private async Task<bool> TryStepAsync(Parts work, int domainId, CancellationToken cancellationToken)
    {
        if (stops.IsPaused(domainId))
        {
            return false;
        }

        try
        {
            if (await GlossaryChecking.IsWaitedForAsync(work.Source, domainId, cancellationToken).ConfigureAwait(false))
            {
                return await StepAsync(work, domainId, cancellationToken).ConfigureAwait(false);
            }

            stops.Clear(domainId);
            return false;
        }
        catch (Exception failure) when (ServingFailure.CanReport(failure) && !cancellationToken.IsCancellationRequested)
        {
            stops.Stop(domainId);
            Logger.GlossaryInterrupted(domainId, failure.GetType().Name);
            return false;
        }
    }

    private async Task<bool> StepAsync(Parts work, int domainId, CancellationToken cancellationToken)
    {
        using var reading = await work.Key.ReadAsync(cancellationToken).ConfigureAwait(false);
        if (reading.Failure is not null)
        {
            stops.Stop(domainId);
            Logger.GlossaryKeyUnread(domainId);
            return false;
        }

        var content = CompositionRoot.ContentOf(reading, await RegisteredLabels.ReadAsync(work.Source, cancellationToken).ConfigureAwait(false));
        var checking = CompositionRoot.GlossaryCheckingOf(work.Source, content);
        var stepped = await checking.StepAsync(domainId, cancellationToken).ConfigureAwait(false);
        stops.Clear(domainId);
        if (stepped is not { } step)
        {
            return false;
        }

        if (step.State != GlossaryEntryState.Checking)
        {
            Logger.GlossaryChecked(step.EntryId, domainId, step.State);
        }

        return true;
    }

    /// <summary>What the worker checks with: the database and the source of the master key, read for each step and let go at its end.</summary>
    internal sealed record Parts(NpgsqlDataSource Source, IMasterKeySource Key);
}
