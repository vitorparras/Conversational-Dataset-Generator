using Core.Host.Supervision;
using Core.Platform.Configuration;
using Core.Platform.Configuration.Sources;
using Core.Platform.Startup;
using Core.Tests.Support.Annotation;
using Core.Tests.Support.Harness;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Core.Host.Tests.Supervision;

/// <summary>The restarter as the root has it: registered once among the services of the host, and ended by the core beginning to stop.</summary>
public sealed class RestarterRootTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    [Fact]
    public void HostPreparedByTheRootRunsOneRestarter()
    {
        var loaded = ClosedConfiguration.Load(
            HostConfiguration.Schema(migrating: false, comparing: false),
            new StrictArgumentsSource(
                [
                    "--Recognizer:Kind=fake", "--Installation:Kind=demonstracao", $"--Taxonomy:Folder={TaxonomyFiles.Folder}",
                    HostInstallation.ResetLinkLifetimeArgument, HostInstallation.ResetLinkAddressArgument, HostInstallation.WorkFactorArgument,
                    .. HostInstallation.SessionArguments, .. HostInstallation.GrantLimitsArguments, HostInstallation.DraftLifetimeArgument,
                    HostInstallation.IngestionConditionsArgument, HostInstallation.SmallSliceLimitsArgument, HostInstallation.VerificationIntervalArgument,
                    HostInstallation.SealArgument, HostInstallation.InstallationIdArgument, .. HostInstallation.TlsArguments,
                    HostInstallation.ServerLogArgument, HostInstallation.CompareIntervalArgument, .. HostInstallation.MasterKeyArguments,
                    "--Database:Host=127.0.0.1:1", "--Database:Name=zqx", "--Database:Username=zqx_app", "--Database:Password=" + SyntheticPassword.New(),
                ]));
        Assert.Empty(loaded.Problems);

        var builder = CompositionRoot.Prepared(loaded, fileLog: null, TimeSpan.FromSeconds(30), Array.Empty<IStartupCheck>());

        _ = Assert.Single(builder.Services, service => service.ServiceType == typeof(IHostedService) && service.ImplementationFactory is Func<IServiceProvider, ServiceRestarter>);
    }

    [Fact]
    public async Task RestarterOfTheRootEndsWhenTheCoreBeginsToStop()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var harness = new SupervisionHarness();
        using var log = new RecordedLog();
        var watch = new ServiceProcessWatch();
        await using var root = await RestarterRoot.WithAsync(watch, harness.SupervisorFor("zqx-none", watch), new ManualClock(), log);
        using var restarter = ServiceRestarter.Of(root, RestarterRoot.Values);
        await restarter.StartAsync(cancellationToken);
        Assert.False(restarter.ExecuteTask!.IsCompleted);

        root.GetRequiredService<IHostApplicationLifetime>().StopApplication();
        await restarter.ExecuteTask.WaitAsync(Patience, cancellationToken);

        Assert.Empty(log.Lines);
    }
}
