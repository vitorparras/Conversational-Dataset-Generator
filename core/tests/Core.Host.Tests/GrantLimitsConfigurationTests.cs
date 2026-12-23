using Core.Platform.Configuration;
using Core.Platform.Startup;

namespace Core.Host.Tests;

/// <summary>
/// The serving host does not start without the longest term of a grant and the lead of the notice of a grant that ends soon, both with no default (#601, P6), names each key missing,
/// and refuses a value that is not a whole number of days in the range.
/// </summary>
[Trait("Category", "Database")]
public sealed class GrantLimitsConfigurationTests
{
    [Fact]
    public async Task MaximumGrantDaysIsRequiredAtStart()
    {
        var installation = HostInstallation.Built(HostProcess.FreeAddress()) with { DeclaresGrantLimits = false };

        var exit = await HostProcess.RunToExitAsync(installation, HostProcess.StartupTimeout, TestContext.Current.CancellationToken);

        Assert.Equal((int)ExitCode.ConfigurationRefused, exit.Code);
        Assert.Contains("'Grants:MaximumDays'", exit.Error, StringComparison.Ordinal);
        Assert.Contains("'Grants:NoticeLead'", exit.Error, StringComparison.Ordinal);
        Assert.Contains("não tem valor padrão", exit.Error, StringComparison.Ordinal);
    }

    /// <summary>The daily warning of a grant ending (#596) takes its lead from the one key, so a host given only the longest term does not start, and names the lead alone.</summary>
    [Fact]
    public async Task NoticeLeadIsRequiredAtStart()
    {
        var installation = HostInstallation.Built(HostProcess.FreeAddress()) with
        {
            DeclaresGrantLimits = false,
            Environment = new Dictionary<string, string> { ["CDG_Grants__MaximumDays"] = "90" },
        };

        var exit = await HostProcess.RunToExitAsync(installation, HostProcess.StartupTimeout, TestContext.Current.CancellationToken);

        Assert.Equal((int)ExitCode.ConfigurationRefused, exit.Code);
        Assert.Contains("'Grants:NoticeLead'", exit.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("'Grants:MaximumDays'", exit.Error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("1", true)]
    [InlineData("90", true)]
    [InlineData("3650", true)]
    [InlineData("0", false)]
    [InlineData("3651", false)]
    [InlineData("-7", false)]
    [InlineData("7.5", false)]
    [InlineData("sete", false)]
    public void EachLimitIsAWholeNumberOfDaysFromOneToTenYears(string declared, bool accepted)
    {
        var values = new Dictionary<string, string> { [GrantLimitsConfiguration.MaximumDaysPath] = declared, [GrantLimitsConfiguration.NoticeLeadPath] = declared };

        var refusals = GrantLimitsConfiguration.Refusals(values);

        Assert.Equal(accepted ? 0 : 2, refusals.Count);
        Assert.All(refusals, refusal => Assert.Equal(ConfigurationProblemKind.ValueNotAccepted, refusal.Kind));
    }

    [Fact]
    public void TheLimitsReadAsDays()
    {
        var values = new Dictionary<string, string> { [GrantLimitsConfiguration.MaximumDaysPath] = "90", [GrantLimitsConfiguration.NoticeLeadPath] = "7" };

        Assert.Equal(new GrantLimits(90, 7), GrantLimitsConfiguration.Of(values));
    }
}
