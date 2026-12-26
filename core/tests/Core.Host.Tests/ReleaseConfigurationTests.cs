using Core.Export;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Startup;

namespace Core.Host.Tests;

/// <summary>The limits of sufficiency of each domain: none is required to start, a malformed one stops the start naming its key, and each domain takes only its own.</summary>
public sealed class ReleaseConfigurationTests
{
    [Trait("Category", "Database")]
    [DatabaseTheory]
    [InlineData("Export:MinimumItems", "zqx-a=0")]
    [InlineData("Export:MinimumPerCategory", "zqx-a")]
    [InlineData("Export:LargestRatio", "zqx-a=2,zqx-a=3")]
    public async Task MalformedFloorStopsTheStart(string key, string declared)
    {
        var exit = await RunWithAsync($"--{key}={declared}");

        Assert.Equal((int)ExitCode.ConfigurationRefused, exit.Code);
        Assert.Contains($"'{key}'", exit.Error, StringComparison.Ordinal);
        Assert.Contains($"'{declared}'", exit.Error, StringComparison.Ordinal);
        Assert.Contains(MetricsConfiguration.Accepted, exit.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void LimitsNotDeclaredAreNotRefusedAtTheStart() => Assert.Empty(ReleaseConfiguration.Refusals(new Dictionary<string, string>()));

    [Fact]
    public void EachDomainTakesItsOwnLimitsAndNoneWhereItHasNone()
    {
        var values = new Dictionary<string, string>
        {
            [ReleaseConfiguration.MinimumItemsPath] = "zqx-a=30,zqx-b=40",
            [ReleaseConfiguration.MinimumOfEachPath] = "zqx-a=5",
            [ReleaseConfiguration.LargestRatioPath] = "zqx-a=3",
        };

        Assert.Equal(new ExportFloors(30, 5, 3), ReleaseConfiguration.Floors(values, "zqx-a"));
        Assert.Equal(new ExportFloors(40, null, null), ReleaseConfiguration.Floors(values, "zqx-b"));
        Assert.Equal(new ExportFloors(null, null, null), ReleaseConfiguration.Floors(values, "zqx-c"));
    }

    private static Task<HostExit> RunWithAsync(string argument)
    {
        var installation = HostInstallation.Built(HostProcess.FreeAddress());
        return HostProcess.RunToExitAsync(installation with { Arguments = [.. installation.Arguments, argument] }, HostProcess.StartupTimeout, TestContext.Current.CancellationToken);
    }
}
