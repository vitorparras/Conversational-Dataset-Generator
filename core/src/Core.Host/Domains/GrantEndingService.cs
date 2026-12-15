using Core.Persistence.Content.Assigning;
using Core.Persistence.People;
using Npgsql;

namespace Core.Host.Domains;

/// <summary>
/// Warns, once at the start and then every day, whoever granted each grant that reaches the lead of <c>Grants:NoticeLead</c> before its end (#596, #113 CA-3): the curator who granted it by
/// the screen while active, or, for a grant of the command or of a person no longer active, the curation of its domain; a grant with nobody to warn is told in the log by count. Each pair
/// of grant and person is warned once, so the rounds after the first add nothing. A round that fails, for whatever reason the process can still report, is told in the log by the type
/// of its failure and tried again after <see cref="Retry"/>, and the server stays up. The same round removes the assignments of the grants that ended, whether or not the warning ran. With no database there are no grants, and the service then does nothing.
/// </summary>
internal sealed class GrantEndingService(NpgsqlDataSource? source, int leadDays, TimeProvider clock, ILogger<GrantEndingService> logger) : BackgroundService
{
    /// <summary>How often the grants are looked at; a day, since the lead is told in days.</summary>
    internal static readonly TimeSpan Interval = TimeSpan.FromDays(1);

    /// <summary>How long after a round that failed the next one runs, so that a database not yet up at the start is not left for a day.</summary>
    internal static readonly TimeSpan Retry = TimeSpan.FromMinutes(15);

    /// <summary>The service of the root; with no database, one with nothing to warn.</summary>
    /// <param name="provider">The container of the host.</param>
    /// <param name="values">The configuration in force, judged at the start.</param>
    internal static GrantEndingService Of(IServiceProvider provider, IReadOnlyDictionary<string, string> values) => new(
        provider.GetRequiredService<ServiceProvider>().GetService<NpgsqlDataSource>(),
        GrantLimitsConfiguration.Of(values).NoticeLeadDays,
        provider.GetRequiredService<TimeProvider>(),
        provider.GetRequiredService<ILogger<GrantEndingService>>());

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (source is null)
        {
            return;
        }

        var (notices, assignments) = (new PersonNotices(source), new Assignments(source, clock));

        try
        {
            while (true)
            {
                var done = await RunOnceAsync(notices, assignments, stoppingToken).ConfigureAwait(false);
                await Task.Delay(done ? Interval : Retry, clock, stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The host is stopping; the next start warns what this round did not.
        }
    }

    /// <summary>One round; whether both parts ran to their end. The removal runs whatever came of the warning.</summary>
    private async Task<bool> RunOnceAsync(PersonNotices notices, Assignments assignments, CancellationToken cancellationToken)
    {
        var warned = await WarnedAsync(notices, cancellationToken).ConfigureAwait(false);
        return await RemovedAsync(assignments, cancellationToken).ConfigureAwait(false) && warned;
    }

    // The service is the last level of its own work, so any failure the process can still report is told and the host keeps serving.
    private async Task<bool> WarnedAsync(PersonNotices notices, CancellationToken cancellationToken)
    {
        try
        {
            if (await notices.NotifyEndingGrantsAsync(leadDays, cancellationToken).ConfigureAwait(false) is var nobody and > 0)
            {
                logger.EndingGrantsUnwarned(nobody);
            }

            return true;
        }
        catch (Exception failure) when (ServingFailure.CanReport(failure) && !cancellationToken.IsCancellationRequested)
        {
            logger.EndingNoticeFailed(failure.GetType().FullName ?? failure.GetType().Name);
            return false;
        }
    }

    private async Task<bool> RemovedAsync(Assignments assignments, CancellationToken cancellationToken)
    {
        try
        {
            if (await assignments.RemoveExpiredAsync(cancellationToken).ConfigureAwait(false) is not { } refusal)
            {
                return true;
            }

            logger.ExpiredAssignmentsKept(refusal.ToString());
            return false;
        }
        catch (Exception failure) when (ServingFailure.CanReport(failure) && !cancellationToken.IsCancellationRequested)
        {
            logger.ExpiredAssignmentsFailed(failure.GetType().FullName ?? failure.GetType().Name);
            return false;
        }
    }
}
