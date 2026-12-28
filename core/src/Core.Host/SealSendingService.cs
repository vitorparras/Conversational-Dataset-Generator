using Core.Boundary.Http;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Verification;
using Npgsql;

namespace Core.Host;

/// <summary>
/// Sends the seal of the chain to the destination the installation declared, once a day: the seal of the tip is made and sent, and only when it arrived is it recorded in the chain, as the seal
/// that was sent and not as the tip of the moment of the record. A failure writes nothing and is told in the log with its reason and the count of the seal; the next try comes at the next
/// interval. A production of an export has the seal sent at once, whatever the day. The manual situation has nothing to send, and a host with no database has no chain: the service then does nothing.
/// </summary>
internal sealed class SealSendingService : BackgroundService
{
    internal static readonly TimeSpan Interval = TimeSpan.FromDays(1);

    private readonly SealSteps? steps;
    private readonly TimeProvider time;
    private readonly ILoggerFactory loggers;
    private readonly SealDelivery? delivery;

    internal SealSendingService(IServiceProvider host)
        : this(host, DeliveryOf(host))
    {
    }

    private SealSendingService(IServiceProvider host, SealDelivery? delivery)
        : this(StepsOf(host, delivery), host.GetRequiredService<TimeProvider>(), host.GetRequiredService<ILoggerFactory>())
    {
        this.delivery = delivery;
    }

    internal SealSendingService(SealSteps? steps, TimeProvider time, ILoggerFactory loggers)
    {
        this.steps = steps;
        this.time = time;
        this.loggers = loggers;
    }

    public override void Dispose()
    {
        delivery?.Dispose();
        base.Dispose();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (steps is null)
        {
            return;
        }

        try
        {
            await Task.Delay(await WaitAsync(steps, stoppingToken).ConfigureAwait(false), time, stoppingToken).ConfigureAwait(false);
            while (true)
            {
                _ = await SendOnceAsync(steps, stoppingToken).ConfigureAwait(false);
                await Task.Delay(Interval, time, stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The host is stopping: ending is not a failure.
        }
    }

    /// <summary>Sends the seal of the tip now, and says how it ended; none when the installation has a person keep it, and nothing is sent.</summary>
    internal async Task<SealSending?> SendNowAsync(CancellationToken cancellationToken) => steps is null ? null : await SendOnceAsync(steps, cancellationToken).ConfigureAwait(false);

    private static SealDelivery? DeliveryOf(IServiceProvider host) =>
        host.GetRequiredService<SealDeclaration>() is { Situation: not SealSituation.Manual, Destination: { } destination } ? SealDelivery.To(destination) : null;

    internal static SealSteps? StepsOf(IServiceProvider host, SealDelivery? delivery)
    {
        var startup = host.GetRequiredService<ServiceProvider>();
        var source = startup.GetService<NpgsqlDataSource>();
        if (delivery is null || source is null)
        {
            return null;
        }

        var sealer = new ChainSealer(source, host.GetRequiredService<TimeProvider>()) { Identity = startup.GetService<SealIdentity>() };
        return new SealSteps(sealer.MakeAsync, delivery.SendAsync, (sent, token) => sealer.RecordAsync(sent, CustodyAuthor.System, token), new RecordedSealReader(source).LastAsync);
    }

    private async Task<TimeSpan> WaitAsync(SealSteps toSend, CancellationToken cancellationToken)
    {
        try
        {
            var last = await toSend.Last(cancellationToken).ConfigureAwait(false);
            return last is { } recorded && recorded + Interval > time.GetUtcNow() ? recorded + Interval - time.GetUtcNow() : TimeSpan.Zero;
        }
        catch (Exception failure) when (ServingFailure.CanReport(failure) && !cancellationToken.IsCancellationRequested)
        {
            loggers.CreateLogger<SealSendingService>().SealSendingFailed(failure.GetType().Name);
            return TimeSpan.Zero;
        }
    }

    private async Task<SealSending> SendOnceAsync(SealSteps toSend, CancellationToken cancellationToken)
    {
        var logger = loggers.CreateLogger<SealSendingService>();
        try
        {
            var made = await toSend.Make(cancellationToken).ConfigureAwait(false);
            var sent = await toSend.Send(made.ToText(), cancellationToken).ConfigureAwait(false);
            if (sent.Delivered)
            {
                return Report(logger, made, await toSend.Record(made, cancellationToken).ConfigureAwait(false));
            }

            logger.SealNotDelivered(sent.Failure, sent.Status, made.Events);
            return SealSending.NotDelivered;
        }
        catch (Exception failure) when (ServingFailure.CanReport(failure) && !cancellationToken.IsCancellationRequested)
        {
            logger.SealSendingFailed(failure.GetType().Name);
            return ReleaseCheckService.MayPass(failure) ? SealSending.Interrupted : SealSending.Failed;
        }
    }

    private static SealSending Report(ILogger logger, ChainSeal made, SealRecording recording)
    {
        if (recording.Seal is null)
        {
            logger.SealSentButNotRecorded(made.Events, recording.Recorded.Outcome);
            return recording.Recorded.Outcome is CustodyOutcome.Conflict or CustodyOutcome.ChainBroken ? SealSending.Interrupted : SealSending.Failed;
        }

        logger.SealSentAndRecorded(made.Events, recording.Recorded.Sequence);
        return SealSending.Recorded;
    }
}
