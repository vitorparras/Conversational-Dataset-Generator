using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Npgsql;

namespace Core.Host.Supervision;

/// <summary>
/// Starts the language service again when its process ends while the core is up: one attempt after each of the <see cref="Waits"/>, stopping at the first that works. The attempts already
/// used are forgotten once the service has stayed up for <see cref="Forgets"/>; when none is left the service stays unavailable until the core is started again. How each attempt ended goes
/// to the log and to the chain, how the loss ended goes to the screen of the state, and a chain that does not take it never holds the next attempt back.
/// </summary>
internal sealed class ServiceRestarter : BackgroundService
{
    private static readonly TimeSpan Forgets = TimeSpan.FromHours(1);
    private static readonly TimeSpan[] Waits = [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5)];

    private readonly RestartPlan plan;
    private readonly TimeProvider clock;
    private readonly ILoggerFactory loggers;

    internal ServiceRestarter(RestartPlan plan, TimeProvider clock, ILoggerFactory loggers) => (this.plan, this.clock, this.loggers) = (plan, clock, loggers);

    /// <summary>How many attempts there are.</summary>
    internal static int Attempts => Waits.Length;

    private ILogger Logger => loggers.CreateLogger<ServiceRestarter>();

    /// <summary>The restarter of the root, over the supervisor and the watch the checks left.</summary>
    /// <param name="host">The container of the host.</param>
    /// <param name="values">The configuration in force, judged at the start.</param>
    internal static ServiceRestarter Of(IServiceProvider host, IReadOnlyDictionary<string, string> values)
    {
        var startup = host.GetRequiredService<ServiceProvider>();
        var timeout = TimeSpan.FromSeconds(LanguageServiceConfiguration.StartupSeconds(values[LanguageServiceConfiguration.StartupTimeoutPath])!.Value);
        return new(
            new RestartPlan(
                token => startup.GetRequiredService<ServiceProcessWatch>().LostAsync(token),
                (attempt, token) => startup.GetRequiredService<LanguageServiceSupervisor>()
                    .RestartAsync(new RestartRequest(RestartRequester.Core, Guid.NewGuid(), attempt), timeout, token),
                startup.GetService<NpgsqlDataSource>() is { } source ? new CustodyChain(source).AppendAsync : null,
                ended => startup.GetRequiredService<ServiceProcessWatch>().Tell(ended),
                host.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping),
            host.GetRequiredService<TimeProvider>(),
            host.GetRequiredService<ILoggerFactory>());
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // The host stops its services only after the requests in flight end, which may outlast a wait.
        using var ending = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, plan.Stopping);
        try
        {
            var used = 0;
            while (true)
            {
                var up = clock.GetTimestamp();
                await plan.LostAsync(ending.Token);
                used = await BringBackAsync(clock.GetElapsedTime(up) >= Forgets ? 0 : used, clock.GetUtcNow(), ending.Token);
            }
        }
        catch (OperationCanceledException) when (ending.IsCancellationRequested)
        {
            // The core is ending, and the service ends with it.
        }
    }

    /// <summary>Tries until the service comes back or no attempt is left; how many attempts are used by then.</summary>
    private async Task<int> BringBackAsync(int used, DateTimeOffset lostAt, CancellationToken cancellationToken)
    {
        while (used < Attempts)
        {
            await Task.Delay(Waits[used], clock, cancellationToken);
            used++;
            var outcome = await TryAsync(used, cancellationToken);
            Logger.RestartAttempted(outcome == StartOutcome.Started ? LogLevel.Information : LogLevel.Error, used, Attempts, outcome);
            await RecordAsync(used, outcome == StartOutcome.Started);
            if (outcome == StartOutcome.Started)
            {
                plan.Tell(new LastRestart(lostAt, clock.GetUtcNow(), used));
                return used;
            }
        }

        plan.Tell(new LastRestart(lostAt, BackAt: null, used));
        Logger.RestartsExhausted(Attempts);
        return used;
    }

    // The restarter is the last level of its own work, so a failure the process can still report counts as an attempt that did not work and the core goes on.
    private async Task<StartOutcome> TryAsync(int attempt, CancellationToken cancellationToken)
    {
        try
        {
            return await plan.RestartAsync(attempt, cancellationToken);
        }
        catch (Exception failure) when (ServingFailure.CanReport(failure) && !(failure is OperationCanceledException && cancellationToken.IsCancellationRequested))
        {
            Logger.RestartBroke(attempt, failure.GetType().Name);
            return StartOutcome.NotStarted;
        }
    }

    /// <summary>Writes in the chain an attempt that ended, even when the core has begun to stop.</summary>
    private async Task RecordAsync(int attempt, bool back)
    {
        try
        {
            if (plan.AppendAsync is { } append && await append(CustodyEvent.LanguageServiceRestart(attempt, back), CancellationToken.None) is { Outcome: not CustodyOutcome.Appended } refused)
            {
                Logger.RestartNotRecorded(attempt, refused.Outcome.ToString());
            }
        }
        catch (Exception failure) when (ServingFailure.CanReport(failure))
        {
            Logger.RestartNotRecorded(attempt, failure.GetType().Name);
        }
    }
}
