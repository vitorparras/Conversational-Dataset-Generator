using System.Diagnostics;
using Core.Host.Migration;
using Core.Persistence.Migrations;
using Core.Platform.Configuration;
using Core.Platform.Startup;

namespace Core.Host;

/// <summary>The assembled host, the refusal that kept it from being assembled, or how a migration ended.</summary>
internal sealed class HostLaunch
{
    private readonly HostLaunchState state;
    private readonly WebApplication? app;
    private readonly IReadOnlyList<ConfigurationProblem> problems;
    private readonly StartupReport? report;

    private HostLaunch(
        HostLaunchState state, WebApplication? app, IReadOnlyList<ConfigurationProblem> problems, StartupReport? report)
    {
        this.state = state;
        this.app = app;
        this.problems = problems;
        this.report = report;
    }

    internal static HostLaunch Ready(WebApplication app) => new(HostLaunchState.Ready, app, [], report: null);

    internal static HostLaunch Refused(IReadOnlyList<ConfigurationProblem> problems) =>
        new(HostLaunchState.Refused, app: null, problems, report: null);

    internal static HostLaunch CheckFailed(StartupReport report) =>
        new(HostLaunchState.CheckFailed, app: null, [], report);

    private ExitCode MigrationExit { get; init; }

    internal static HostLaunch Migrated(MigrationOutcome outcome) =>
        Ended(MigrationMode.ExitOf(outcome));

    /// <summary>A mode that serves nothing and ended with the code given.</summary>
    internal static HostLaunch Ended(ExitCode exit) => new(HostLaunchState.Migrated, app: null, [], report: null) { MigrationExit = exit };

    /// <summary>Serves until stopped, or reports why the host was not assembled and ends at once.</summary>
    private AuditCompareOutcome? Comparison { get; init; }

    internal static HostLaunch Compared(AuditCompareOutcome outcome) =>
        new(HostLaunchState.Compared, app: null, [], report: null) { Comparison = outcome };

    internal static HostLaunch Loaded(ExitCode exit) => new(HostLaunchState.Loaded, app: null, [], report: null) { MigrationExit = exit };

    /// <summary>Does the work once over the assembled host, which never opens its port, and lets the host go; one that was not assembled stays as it is, with its refusal.</summary>
    internal async Task<HostLaunch> OnceAsync(Func<IServiceProvider, Task<ExitCode>> work)
    {
        if (app is null)
        {
            return this;
        }

        await using (app.ConfigureAwait(false))
        {
            return Ended(await work(app.Services).ConfigureAwait(false));
        }
    }

    internal async Task<ExitCode> RunAsync() => state switch
    {
        HostLaunchState.Ready => await ServeAsync().ConfigureAwait(false),
        HostLaunchState.Refused => ConfigurationRefusal.Report(Console.Error, problems),
        HostLaunchState.CheckFailed => StartupRefusal.Report(Console.Error, report!),
        HostLaunchState.Migrated or HostLaunchState.Loaded => MigrationExit,
        HostLaunchState.Compared => AuditCompareReport.Write(Console.Out, Console.Error, Comparison!),
        _ => throw new UnreachableException(),
    };

    /// <summary>
    /// Serves until stopped; any failure not fatal to the process, such as a port already taken, ends it with its own code. This is the
    /// one place that turns whatever stops the host into <see cref="ExitCode.ServingFailed"/>, so it catches every exception.
    /// </summary>
    private async Task<ExitCode> ServeAsync()
    {
        try
        {
            await app!.RunAsync().ConfigureAwait(false);
            return ExitCode.Success;
        }
        catch (Exception exception) when (ServingFailure.CanReport(exception))
        {
            return ServingFailure.Report(Console.Error, exception);
        }
    }
}
