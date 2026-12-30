using System.Net;
using System.Text.RegularExpressions;
using Core.Boundary.Http;
using Core.Host.Endpoints;
using Core.Host.Supervision;
using Core.Platform;
using Core.Platform.Startup;
using Core.Platform.Versions;
using Microsoft.Extensions.DependencyInjection;

namespace Core.Host.Tests;

/// <summary>The screen of the state of the system asks the service for its three versions again at each request, so a service replaced meanwhile is said as it is now, and tells how its last loss ended.</summary>
public sealed partial class SystemStateScreenRouteTests
{
    private static readonly VersionReport Core = new(new BuildInfo(VersionValue.Present("9.8.7"), VersionValue.Present("0123456789abcdef"), WorkingTree.Clean));

    [Fact]
    public async Task VersionsAreAskedAgainOnEveryRequest()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var reader = new ScriptedReader(Declared(1), ServiceVersions.Absent, Declared(2));
        await using var host = await HostAsync(new ServiceProcessWatch(), reader, cancellationToken);
        var identifier = host.SeedSession();

        var answered = new List<string[]>();
        foreach (var _ in Enumerable.Range(0, 3))
        {
            using var page = await host.GetAsync(ScreenPaths.State, identifier, encrypted: true, cancellationToken);
            answered.Add(MarkersOf(await page.Content.ReadAsStringAsync(cancellationToken)));
        }

        Assert.Equal(
            [["zqx-contrato-1", "zqx-modelo-1", "zqx-servico-1"], [], ["zqx-contrato-2", "zqx-modelo-2", "zqx-servico-2"]],
            answered);
    }

    [Fact]
    public async Task ServiceThatCameBackInNoAttemptIsSaidOnTheScreen()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var watch = new ServiceProcessWatch();
        await using var host = await HostAsync(watch, new ScriptedReader(ServiceVersions.Absent), cancellationToken);
        watch.Move(ServiceState.Unavailable);
        watch.Tell(new LastRestart(DateTimeOffset.UnixEpoch, BackAt: null, 3));

        using var page = await host.GetAsync(ScreenPaths.State, host.SeedSession(), encrypted: true, cancellationToken);

        Assert.Contains("O serviço de linguagem caiu e as 3 tentativas de religar acabaram. Reinicie o núcleo.", WebUtility.HtmlDecode(await page.Content.ReadAsStringAsync(cancellationToken)), StringComparison.Ordinal);
    }

    private static Task<SessionedHost> HostAsync(ServiceProcessWatch watch, IServiceVersionReader reader, CancellationToken cancellationToken) => SessionedHost.StartAsync(
        services => services.AddSingleton(new StartupReport([], DateTimeOffset.UnixEpoch))
            .AddSingleton(watch)
            .AddSingleton(new Installation(InstallationKind.Real))
            .AddSingleton<AuditComparisonState>()
            .AddSingleton<SealWarningState>()
            .AddSingleton(Core)
            .AddSingleton(reader),
        routes => SystemScreensEndpoint.Map(routes, RecognizerKind.Http),
        cancellationToken);

    private static ServiceVersions Declared(int round) => new(
        VersionValue.Present($"zqx-contrato-{round}"), VersionValue.Present($"zqx-servico-{round}"), VersionValue.Present($"zqx-modelo-{round}"));

    private static string[] MarkersOf(string page) => [.. Marker().Matches(page).Select(match => match.Value).Distinct().Order(StringComparer.Ordinal)];

    [GeneratedRegex("zqx-[a-z]+-[0-9]")]
    private static partial Regex Marker();

    /// <summary>A service that gives, at each asking, the next of the answers it was given.</summary>
    private sealed class ScriptedReader(params ServiceVersions[] answers) : IServiceVersionReader
    {
        private readonly Queue<ServiceVersions> remaining = new(answers);

        public Task<ServiceVersions> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(remaining.Dequeue());
    }
}
