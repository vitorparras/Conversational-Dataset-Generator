using Core.Persistence.People;
using Npgsql;

namespace Core.Host.Domains;

/// <summary>
/// Warns, once at the start and then every day, whoever granted each grant that reaches the lead of <c>Grants:NoticeLead</c> before its end (#596, #113 CA-3): the curator who granted it by
/// the screen, or, for a grant of the command, the curation of its domain. Each pair of grant and person is warned once, so the rounds after the first add nothing. A round the database
/// refuses is told in the log by the type of its failure, and the next day tries again. With no database there are no grants, and the service then does nothing.
/// </summary>
internal sealed class GrantEndingService(PersonNotices? notices, int leadDays, TimeProvider clock, ILogger<GrantEndingService> logger) : BackgroundService
{
    /// <summary>How often the grants are looked at; a day, since the lead is told in days.</summary>
    internal static readonly TimeSpan Interval = TimeSpan.FromDays(1);

    /// <summary>The service of the root; with no database, one with nothing to warn.</summary>
    /// <param name="provider">The container of the host.</param>
    /// <param name="values">The configuration in force, judged at the start.</param>
    internal static GrantEndingService Of(IServiceProvider provider, IReadOnlyDictionary<string, string> values) => new(
        provider.GetRequiredService<ServiceProvider>().GetService<NpgsqlDataSource>() is { } source ? new PersonNotices(source) : null,
        GrantLimitsConfiguration.Of(values).NoticeLeadDays,
        provider.GetRequiredService<TimeProvider>(),
        provider.GetRequiredService<ILogger<GrantEndingService>>());

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (notices is null)
        {
            return;
        }

        using var timer = new PeriodicTimer(Interval, clock);
        try
        {
            do
            {
                await WarnOnceAsync(notices, stoppingToken).ConfigureAwait(false);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The host is stopping; the next start warns what this round did not.
        }
    }

    private async Task WarnOnceAsync(PersonNotices source, CancellationToken cancellationToken)
    {
        try
        {
            _ = await source.NotifyEndingGrantsAsync(leadDays, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception failure) when (failure is NpgsqlException or TimeoutException)
        {
            logger.EndingNoticeFailed(failure.GetType().FullName ?? failure.GetType().Name);
        }
    }
}
