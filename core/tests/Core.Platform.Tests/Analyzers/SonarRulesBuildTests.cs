using Core.Platform.Tests.Logging;

namespace Core.Platform.Tests.Analyzers;

/// <summary>A typical SonarAnalyzer finding in code under <c>core/</c> does not build, whether its default profile reports it or not.</summary>
public sealed class SonarRulesBuildTests
{
    private static readonly Lazy<Task<ProcessOutcome>> Build = new(() =>
        DotnetBuild.OfFixtureAsync("sonar-rules", "SonarRules.csproj", CancellationToken.None));

    [Fact]
    public async Task UnusedPrivateMemberFailsTheBuildWithSonarRuleS1144()
    {
        var build = await Build.Value;

        Assert.NotEqual(0, build.ExitCode);
        Assert.Contains(build.Lines, line => IsRuleIn("UnusedPrivateMember.cs", "S1144", line));
    }

    [Fact]
    public async Task ControlFlowNestedTooDeepFailsTheBuildWithSonarRuleS134ThatTheDefaultProfileLeavesOff()
    {
        var build = await Build.Value;

        Assert.NotEqual(0, build.ExitCode);
        Assert.Contains(build.Lines, line => IsRuleIn("DeepNesting.cs", "S134", line));
    }

    [Fact]
    public async Task TheSonarRulesAreTheOnlyReasonTheFixtureFails()
    {
        var build = await Build.Value;

        var errors = build.Lines.Where(line => line.Contains(": error ", StringComparison.Ordinal));
        Assert.All(errors, line => Assert.Matches(": error S(1144|134):", line));
    }

    private static bool IsRuleIn(string fixtureFile, string rule, string line) =>
        line.Contains(fixtureFile, StringComparison.Ordinal) && line.Contains($"error {rule}", StringComparison.Ordinal);
}
