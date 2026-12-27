using Core.Export;
using Core.Export.Writing;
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
    [InlineData("Export:LegalBasis", "# zqx", ReleaseConfiguration.LegalBasisAccepted)]
    public async Task MalformedValueStopsTheStart(string key, string declared, string accepted = MetricsConfiguration.Accepted)
    {
        var exit = await RunWithAsync($"--{key}={declared}");

        Assert.Equal((int)ExitCode.ConfigurationRefused, exit.Code);
        Assert.Contains($"'{key}'", exit.Error, StringComparison.Ordinal);
        Assert.Contains($"'{declared}'", exit.Error, StringComparison.Ordinal);
        Assert.Contains(accepted, exit.Error, StringComparison.Ordinal);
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

    [Fact]
    public void LegalBasisIsTheDeclaredOneOrTheOneOfAStudy()
    {
        Assert.Equal(DatasetSheet.DefaultLegalBasis, ReleaseConfiguration.LegalBasis(new Dictionary<string, string>()));
        Assert.Equal("zqx-base", ReleaseConfiguration.LegalBasis(Declaring("zqx-base")));
    }

    [Theory]
    [InlineData("Consentimento (LGPD, art. 7º, I); zqx-termo 1/2 - § 2º")]
    [InlineData(DatasetSheet.DefaultLegalBasis)]
    public void LegalBasisInOnePlainLineIsAccepted(string declared) => Assert.Empty(ReleaseConfiguration.Refusals(Declaring(declared)));

    [Theory]
    [InlineData("# zqx")]
    [InlineData("[zqx](zqx)")]
    [InlineData("<b>zqx</b>")]
    [InlineData("zqx\nzqx")]
    [InlineData("zqx\tzqx")]
    [InlineData("zqx\u2028zqx")]
    [InlineData("zqx\u202Ezqx")]
    [InlineData("*zqx*")]
    [InlineData("_zqx_")]
    [InlineData("`zqx`")]
    [InlineData("https://exemplo.invalid")]
    [InlineData("WWW.exemplo.invalid")]
    [InlineData("zqx@exemplo.invalid")]
    [InlineData("&#35;")]
    public void LegalBasisThatWouldChangeTheSheetIsRefused(string declared)
    {
        var problem = Assert.Single(ReleaseConfiguration.Refusals(Declaring(declared)));

        Assert.Equal((ReleaseConfiguration.LegalBasisPath, declared), (problem.Key, problem.Found));
        Assert.Equal([ReleaseConfiguration.LegalBasisAccepted], problem.Accepted!);
    }

    [Fact]
    public void LegalBasisHasALongestLength()
    {
        Assert.Empty(ReleaseConfiguration.Refusals(Declaring(new string('z', 200))));
        Assert.Single(ReleaseConfiguration.Refusals(Declaring(new string('z', 201))));
    }

    private static Dictionary<string, string> Declaring(string basis) => new() { [ReleaseConfiguration.LegalBasisPath] = basis };

    private static Task<HostExit> RunWithAsync(string argument)
    {
        var installation = HostInstallation.Built(HostProcess.FreeAddress());
        return HostProcess.RunToExitAsync(installation with { Arguments = [.. installation.Arguments, argument] }, HostProcess.StartupTimeout, TestContext.Current.CancellationToken);
    }
}
