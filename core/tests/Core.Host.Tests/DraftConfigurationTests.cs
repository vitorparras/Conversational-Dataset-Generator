using Core.Platform.Configuration;
using Core.Platform.Startup;

namespace Core.Host.Tests;

/// <summary>The serving host does not start without how long a draft lasts, which has no default, and refuses a term that is not a duration above zero and within the ceiling.</summary>
[Trait("Category", "Database")]
public sealed class DraftConfigurationTests
{
    [Fact]
    public async Task DraftDeadlineIsRequiredAtStart()
    {
        var installation = HostInstallation.Built(HostProcess.FreeAddress()) with { DeclaresDraftLifetime = false };

        var exit = await HostProcess.RunToExitAsync(installation, HostProcess.StartupTimeout, TestContext.Current.CancellationToken);

        Assert.Equal((int)ExitCode.ConfigurationRefused, exit.Code);
        Assert.Contains("'Annotation:DraftLifetime'", exit.Error, StringComparison.Ordinal);
        Assert.Contains("não tem valor padrão", exit.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void DraftLastsWhatTheConfigurationDeclares() =>
        Assert.Equal(TimeSpan.FromDays(7), DraftConfiguration.Lifetime(new Dictionary<string, string> { [DraftConfiguration.LifetimePath] = "7.00:00:00" }));

    [Theory]
    [InlineData("00:00:01", true)]
    [InlineData("7.00:00:00", true)]
    [InlineData("30.00:00:00", true)]
    [InlineData("30.00:00:01", false)]
    [InlineData("00:00:00", false)]
    [InlineData("-1.00:00:00", false)]
    [InlineData("sete dias", false)]
    public void TermIsADurationAboveZeroAndWithinTheCeiling(string declared, bool accepted)
    {
        var refusals = DraftConfiguration.Refusals(new Dictionary<string, string> { [DraftConfiguration.LifetimePath] = declared });

        Assert.Equal(accepted ? 0 : 1, refusals.Count);
        Assert.All(refusals, refusal => Assert.Equal((ConfigurationProblemKind.ValueNotAccepted, DraftConfiguration.LifetimePath), (refusal.Kind, refusal.Key)));
    }
}
