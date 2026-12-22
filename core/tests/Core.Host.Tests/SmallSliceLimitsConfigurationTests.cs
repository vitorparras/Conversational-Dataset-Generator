using Core.Persistence.Tests.Fixtures;
using Core.Platform.Startup;

namespace Core.Host.Tests;

/// <summary>
/// The serving host does not start without the limit of the small slice of each domain: the key absent, an entry that is not a name and a whole number from one, or a name repeated are
/// refused naming the key, and a domain of the database with no entry is refused at the start naming the domain. The migration mode, which shows no count, does not ask for it.
/// </summary>
public sealed class SmallSliceLimitsConfigurationTests
{
    [Fact]
    public async Task HostWithoutTheLimitsEndsWithTheRefusalCodeAndNamesTheKey()
    {
        var exit = await RunWithAsync();

        Assert.Equal((int)ExitCode.ConfigurationRefused, exit.Code);
        Assert.Contains("'Metrics:SmallSliceLimits'", exit.Error, StringComparison.Ordinal);
        Assert.Contains("não tem valor padrão", exit.Error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("zqx-a=0")]
    [InlineData("zqx-a=-1")]
    [InlineData("zqx-a=x")]
    [InlineData("zqx-a")]
    [InlineData("=5")]
    [InlineData("zqx-a=5,zqx-a=6")]
    [InlineData("zqx-a=5,,zqx-b=6")]
    public async Task LimitsThatAreNotOneEntryPerDomainAreRefusedNamingTheKeyTheValueAndWhatIsAccepted(string declared)
    {
        var exit = await RunWithAsync($"--Metrics:SmallSliceLimits={declared}");

        Assert.Equal((int)ExitCode.ConfigurationRefused, exit.Code);
        Assert.Contains("'Metrics:SmallSliceLimits'", exit.Error, StringComparison.Ordinal);
        Assert.Contains($"'{declared}'", exit.Error, StringComparison.Ordinal);
        Assert.Contains(MetricsConfiguration.Accepted, exit.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void EachNameTakesItsLimitAndANameMayHoldAnEqualsSign()
    {
        var limits = MetricsConfiguration.Limits(new Dictionary<string, string> { [MetricsConfiguration.SmallSliceLimitsPath] = " zqx-a = 10 ,zqx=b=5" });

        Assert.Equal(new Dictionary<string, int> { ["zqx-a"] = 10, ["zqx=b"] = 5 }, limits);
    }

    [Fact]
    public async Task ReliableBaseThatIsNotOneEntryPerDomainIsRefusedNamingTheKey()
    {
        var exit = await RunWithAsync("--Metrics:SmallSliceLimits=zqx-a=5", "--Metrics:ReliableBases=zqx-a=0");

        Assert.Equal((int)ExitCode.ConfigurationRefused, exit.Code);
        Assert.Contains("'Metrics:ReliableBases'", exit.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("'Metrics:SmallSliceLimits'", exit.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void ReliableBaseIsDeclaredByDomainAndApartFromTheLimits()
    {
        var values = new Dictionary<string, string> { [MetricsConfiguration.SmallSliceLimitsPath] = "zqx-a=10", [MetricsConfiguration.ReliableBasesPath] = "zqx-b=50" };

        Assert.Equal(new Dictionary<string, int> { ["zqx-b"] = 50 }, MetricsConfiguration.ReliableBases(values));
        Assert.Empty(MetricsConfiguration.ReliableBases(new Dictionary<string, string>()));
    }

    [Fact]
    public void DomainsWithoutALimitAreNamedInTheOrderGiven()
    {
        var limits = new Dictionary<string, int> { ["zqx-a"] = 10 };

        Assert.Equal(["zqx-c", "zqx-b"], MetricsConfiguration.Missing(["zqx-c", "zqx-a", "zqx-b"], limits));
    }

    [Trait("Category", "Database")]
    [DatabaseFact]
    public async Task SmallSliceLimitIsRequiredPerDomainAtStart()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var database = await ScratchDatabase.MigratedAsync();
        await database.RunAsOwnerAsync("INSERT INTO public.domain (name) VALUES ('zqx-domain-a'), ('zqx-sem-limite')");
        var installation = HostInstallation.Built(HostProcess.FreeAddress()) with { Environment = MigratedDatabase.VariablesOf(database) };

        var exit = await HostProcess.RunToExitAsync(installation, HostProcess.StartupTimeout, cancellationToken);

        Assert.Equal((int)ExitCode.StartupCheckFailed, exit.Code);
        Assert.Contains("domínio sem limite do recorte pequeno declarado: zqx-sem-limite;", exit.Error, StringComparison.Ordinal);
        Assert.Contains("origem esperada: Metrics:SmallSliceLimits", exit.Error, StringComparison.Ordinal);
    }

    private static Task<HostExit> RunWithAsync(params string[] arguments)
    {
        var installation = HostInstallation.Built(HostProcess.FreeAddress()) with { DeclaresSmallSliceLimits = false };
        installation = installation with { Arguments = [.. installation.Arguments, .. arguments] };
        return HostProcess.RunToExitAsync(installation, HostProcess.StartupTimeout, TestContext.Current.CancellationToken);
    }
}
