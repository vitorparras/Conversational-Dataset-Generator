using Core.Annotation;
using Core.Host.Marking;
using Core.Platform.Configuration;
using Core.Platform.Configuration.Sources;
using Core.Platform.Startup;
using Core.Tests.Support.Harness;
using Microsoft.Extensions.DependencyInjection;

namespace Core.Host.Tests.Annotation;

/// <summary>The host as the root prepares it, with no database: the desk of the annotation and the openings of its form are registered, one of each.</summary>
public sealed class MarkingRootTests
{
    [Fact]
    public async Task HostPreparedByTheRootHasOneDeskAndOneStoreOfOpenings()
    {
        var loaded = Loaded();
        var builder = CompositionRoot.Prepared(loaded, fileLog: null, TimeSpan.FromSeconds(30), Array.Empty<IStartupCheck>());
        _ = builder.Services.AddSingleton(new TaxonomiesInForce());
        await using var root = builder.Services.BuildServiceProvider();

        Assert.Empty(loaded.Problems);
        Assert.Same(root.GetRequiredService<MarkingDesk>(), root.GetRequiredService<MarkingDesk>());
        Assert.Same(root.GetRequiredService<OpenedForms>(), root.GetRequiredService<OpenedForms>());
    }

    /// <summary>The configuration of an installation the start takes, whose database is declared and never reached.</summary>
    private static ConfigurationLoadResult Loaded() =>
        ClosedConfiguration.Load(
            HostConfiguration.Schema(migrating: false, comparing: false),
            new StrictArgumentsSource(
                [
                    .. new HostInstallation(string.Empty, string.Empty, ["--Recognizer:Kind=fake"]) { ProvidesLanguageService = false }.LaunchArguments,
                    "--Database:Host=127.0.0.1:1", "--Database:Name=zqx", "--Database:Username=zqx_app", "--Database:Password=" + SyntheticPassword.New(),
                ]));
}
