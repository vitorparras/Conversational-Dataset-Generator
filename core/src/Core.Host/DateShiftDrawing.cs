using Core.Ingestion.Contracts.Dating;
using Core.Persistence.Content;
using Core.Persistence.Content.Dating;
using Core.Persistence.Domains;
using Core.Platform.Keys;
using Npgsql;

namespace Core.Host;

/// <summary>
/// Draws, once at the start, the shift of the dates of each domain that holds none; the export only reads it. A shift that does not open stays as it is, and a failure keeps the server up:
/// both are told in the log by the domain, and the export of that domain stays refused until a start that succeeds. With no database it does nothing.
/// </summary>
internal sealed class DateShiftDrawing(NpgsqlDataSource? source, IMasterKeySource? key, ILogger<DateShiftDrawing> logger) : BackgroundService
{
    /// <summary>The service of the root; with no database, one with nothing to draw.</summary>
    /// <param name="provider">The container of the host.</param>
    internal static DateShiftDrawing Of(IServiceProvider provider)
    {
        var startup = provider.GetRequiredService<ServiceProvider>();
        return new(startup.GetService<NpgsqlDataSource>(), startup.GetService<IMasterKeySource>(), provider.GetRequiredService<ILogger<DateShiftDrawing>>());
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (source is null || key is null)
        {
            return;
        }

        try
        {
            await DrawAsync(source, key, stoppingToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The host is stopping; the next start draws what this one did not.
        }
        catch (Exception failure) when (ServingFailure.CanReport(failure))
        {
            logger.DateShiftDomainsUnread(failure.GetType().Name);
        }
    }

    private async Task DrawAsync(NpgsqlDataSource data, IMasterKeySource keys, CancellationToken cancellationToken)
    {
        var domains = await new DomainListing(data).ListAsync(cancellationToken).ConfigureAwait(false);
        using var reading = await keys.ReadAsync(cancellationToken).ConfigureAwait(false);
        if (reading.Failure is not null)
        {
            logger.DateShiftKeyUnread();
            return;
        }

        var shifts = CompositionRoot.ShiftsOf(data, CompositionRoot.ContentOf(reading, await RegisteredLabels.ReadAsync(data, cancellationToken).ConfigureAwait(false)));
        foreach (var domain in domains)
        {
            await EstablishAsync(shifts, domain.Id, cancellationToken).ConfigureAwait(false);
        }
    }

    // A domain that fails does not keep the others without theirs.
    private async Task EstablishAsync(DateShifts shifts, int domainId, CancellationToken cancellationToken)
    {
        try
        {
            if ((await shifts.EstablishAsync(ContentActor.Of(SystemWork.Taxonomy), domainId, cancellationToken).ConfigureAwait(false)).Outcome == DateShiftOutcome.Lost)
            {
                logger.DateShiftLost(domainId);
            }
        }
        catch (Exception failure) when (ServingFailure.CanReport(failure) && !cancellationToken.IsCancellationRequested)
        {
            logger.DateShiftNotDrawn(domainId, failure.GetType().Name);
        }
    }
}
