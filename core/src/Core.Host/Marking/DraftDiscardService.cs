using Core.Persistence.Content.Drafting;

namespace Core.Host.Marking;

/// <summary>
/// Removes the drafts of the annotation past their term, at the start and then at every <see cref="Interval"/>; a draft past its term is not given back meanwhile. A round that fails is
/// told in the log by the type of its failure, the next one tries again, and the server stays up. With no database there are no drafts, and the service then does nothing.
/// </summary>
internal sealed class DraftDiscardService(AnnotationDrafts? drafts, TimeProvider clock, ILogger<DraftDiscardService> logger) : BackgroundService
{
    /// <summary>How long a draft past its term may still be stored.</summary>
    internal static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (drafts is null)
        {
            return;
        }

        try
        {
            while (true)
            {
                await RunOnceAsync(drafts, stoppingToken).ConfigureAwait(false);
                await Task.Delay(Interval, clock, stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The host is stopping; the next start removes what this round did not.
        }
    }

    // The service is the last level of its own work, so any failure the process can still report is told and the host keeps serving.
    private async Task RunOnceAsync(AnnotationDrafts kept, CancellationToken cancellationToken)
    {
        try
        {
            await kept.DiscardExpiredAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception failure) when (ServingFailure.CanReport(failure) && !cancellationToken.IsCancellationRequested)
        {
            logger.DraftsNotDiscarded(failure.GetType().FullName ?? failure.GetType().Name);
        }
    }
}
