using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;

namespace Core.Tests.Architecture.CodeRules;

/// <summary>The compiler gives the SonarAnalyzer rules on by default and the kept ones as errors to every production source, whatever way the configs are written.</summary>
public sealed partial class SonarSeverityTests
{
    private const string Fixtures = "sonar-severity";

    private static readonly SonarRule[] SampleRules =
    [
        new("S1", DiagnosticSeverity.Warning, EnabledByDefault: false),
        new("S1451", DiagnosticSeverity.Warning, EnabledByDefault: false),
        new("S2", DiagnosticSeverity.Warning, EnabledByDefault: false),
        new("S3", DiagnosticSeverity.Warning, EnabledByDefault: true),
    ];

    private static readonly string[] SampleKept = ["S1", "S1451"];

    public static TheoryData<string> ProductionProjectNames() =>
        [.. SourceTree.ProductionProjects().Select(project => project.ModuleName)];

    [Theory]
    [MemberData(nameof(ProductionProjectNames))]
    public void ProductionProjectGetsTheSonarRulesOnByDefaultAndTheKeptOnesAsErrors(string projectName)
    {
        var invocation = CompilerInvocation.Of(SourceTree.ProductionProject(projectName).Path);
        var rules = SonarRuleCatalog.Load(SonarRuleCatalog.AnalyzerPath);

        var violations = SonarSeverityRules.Check(rules, SonarSeverityRules.Kept, invocation, RepositoryRoot());

        Assert.All(SonarSeverityRules.Kept, kept => Assert.Contains(rules, rule => rule.Id == kept && rule.NeedsExplicitSeverity));
        Assert.Empty(violations);
    }

    [Fact]
    public void RootConfigTurnsOnAsErrorExactlyTheKeptSonarRules()
    {
        var turnedOn = SonarTurnedOn().Matches(RepositoryRoot().Text).Select(match => match.Groups["id"].Value);

        Assert.Equal(["S104", "S106", "S107", "S134", "S138", "S1312", "S2221", "S4212", "S5042"], SonarSeverityRules.Kept);
        Assert.Equal(SonarSeverityRules.Kept.Order(StringComparer.Ordinal), turnedOn.Order(StringComparer.Ordinal));
    }

    [Theory]
    [MemberData(nameof(ProductionProjectNames))]
    public void ProductionProjectGetsTheKeptPlatformRulesAsErrors(string projectName)
    {
        var invocation = CompilerInvocation.Of(SourceTree.ProductionProject(projectName).Path);
        var rules = SonarSeverityRules.KeptPlatform.Select(id => new SonarRule(id, DiagnosticSeverity.Warning, EnabledByDefault: false));

        var violations = SonarSeverityRules.Check(rules, SonarSeverityRules.KeptPlatform, invocation, RepositoryRoot());

        Assert.Equal(17, SonarSeverityRules.KeptPlatform.Length);
        Assert.Empty(violations);
    }

    [Theory]
    [MemberData(nameof(ProductionProjectNames))]
    public void ProductionProjectIsGivenEverySecurityRuleOfTheSdk(string projectName)
    {
        var invocation = CompilerInvocation.Of(SourceTree.ProductionProject(projectName).Path);

        Assert.Empty(AnalyzerConfigRules.CheckEverySecurityRule(invocation));
    }

    [Theory]
    [MemberData(nameof(ProductionProjectNames))]
    public void ProductionProjectLoadsTheSonarAnalyzerTheRulesWereReadFrom(string projectName)
    {
        var invocation = CompilerInvocation.Of(SourceTree.ProductionProject(projectName).Path);

        var violations = SonarSeverityRules.CheckAnalyzerLoaded(invocation, SonarRuleCatalog.AnalyzerPath);

        Assert.Empty(violations);
        Assert.Empty(invocation.AnalyzerFailures);
    }

    [Theory]
    [MemberData(nameof(ProductionProjectNames))]
    public void ProductionProjectIsGivenNoRuleSet(string projectName)
    {
        var invocation = CompilerInvocation.Of(SourceTree.ProductionProject(projectName).Path);

        Assert.Empty(SonarSeverityRules.CheckNoRuleSet(invocation));
    }

    [Theory]
    [InlineData("Complete")]
    [InlineData("FileSpecific")]
    public void ConfigSwitchingARuleOffWithAReasonWhereItIsAllowedIsAccepted(string fixture)
    {
        var violations = Judged(fixture);

        Assert.Empty(violations);
    }

    [Fact]
    public void RuleTheDefaultProfileLeavesOffAndIsNotKeptIsAcceptedAtItsDefault()
    {
        var violations = Judged("MissingRule");

        Assert.DoesNotContain(violations, violation => violation.Message.StartsWith("S2 ", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("MissingRule", "S1451")]
    [InlineData("LoweredWithoutReason", "S3")]
    [InlineData("EmptyReason", "S1451")]
    [InlineData("HeaderComment", "S1451")]
    [InlineData("InlineComment", "S1451")]
    [InlineData("Colon", "S1451")]
    [InlineData("WrongSection", "S1")]
    [InlineData("GlobalConfig", "S3")]
    [InlineData("WideForOtherRule", "S1")]
    public void ConfigThatLeavesARuleBelowErrorWithoutAllowedReasonIsRefused(string fixture, string rule)
    {
        var violations = Judged(fixture);

        var refused = Assert.Single(violations);
        Assert.StartsWith(rule + " ", refused.Message, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(ProductionProjectNames))]
    public void ProductionProjectIsGivenOnlyTheRootConfigAndTheOnesTheSdkBrings(string projectName)
    {
        var invocation = CompilerInvocation.Of(SourceTree.ProductionProject(projectName).Path);

        Assert.NotEmpty(invocation.AnalyzerConfigPaths);
        Assert.Empty(AnalyzerConfigRules.CheckConfigFiles(invocation, RepositoryRoot()));
    }

    [Theory]
    [MemberData(nameof(ProductionProjectNames))]
    public void ProductionProjectLowersNoDiagnosticInBulkOrByIdAndMarksNoSourceAsGenerated(string projectName)
    {
        var invocation = CompilerInvocation.Of(SourceTree.ProductionProject(projectName).Path);

        Assert.Empty(AnalyzerConfigRules.CheckEffectiveSeverities(invocation, RepositoryRoot()));
    }

    [Theory]
    [InlineData("Complete")]
    [InlineData("FileSpecific")]
    [InlineData("SdkSwitchedOff")]
    public void ConfigsThatTheRootAndTheSdkMayWriteAreAcceptedByTheEffectiveSeverityRules(string fixture)
    {
        var (invocation, root) = Read(fixture);

        Assert.Empty(AnalyzerConfigRules.CheckEffectiveSeverities(invocation, root));
    }

    [Theory]
    [InlineData("BulkInFileSection", "dotnet_analyzer_diagnostic.severity")]
    [InlineData("BulkInAllSources", "dotnet_analyzer_diagnostic.severity")]
    [InlineData("BulkByCategory", "dotnet_analyzer_diagnostic.category-Style.severity")]
    [InlineData("GeneratedCodeMark", "generated_code")]
    [InlineData("LoweredNonSonarId", "CA1000")]
    [InlineData("DefaultSeverity", "CA1851")]
    [InlineData("GlobalDefault", "CA1851")]
    public void ConfigThatLowersDiagnosticsInBulkOrByIdOrMarksSourcesAsGeneratedIsRefused(string fixture, string expected)
    {
        var (invocation, root) = Read(fixture);

        var refused = AnalyzerConfigRules.CheckEffectiveSeverities(invocation, root).ToList();

        Assert.Contains(refused, violation => violation.Message.StartsWith(expected + " ", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ConfigBesideTheRootOneThatTheCompilerIsGivenIsRefused()
    {
        var (invocation, root) = Read("NestedConfig");

        var refused = AnalyzerConfigRules.CheckConfigFiles(invocation, root).ToList();

        var nested = Assert.Single(refused);
        Assert.EndsWith("nested.rules", nested.File, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(ProductionProjectNames))]
    public void ProductionProjectLoadsTheAnalyzersOfThePlatformFromTheSdk(string projectName)
    {
        var invocation = CompilerInvocation.Of(SourceTree.ProductionProject(projectName).Path);

        Assert.Empty(SonarSeverityRules.CheckPlatformAnalyzersLoaded(invocation));
    }

    private static RootConfig RepositoryRoot()
    {
        var path = Path.Combine(Path.GetDirectoryName(SourceTree.CoreRoot)!, ".editorconfig");
        return new RootConfig(File.ReadAllText(path), Path.GetDirectoryName(path)!, path);
    }

    /// <summary>The compiler's own parser reads the command line a build would give for the fixture's config files and its one source.</summary>
    private static List<Violation> Judged(string fixture)
    {
        var (invocation, root) = Read(fixture);

        return [.. SonarSeverityRules.Check(SampleRules, SampleKept, invocation, root)];
    }

    private static (CompilerInvocation Invocation, RootConfig Root) Read(string fixture)
    {
        var directory = Path.Combine(SourceTree.FixturesDirectory, Fixtures, fixture, "App");
        var configs = Directory.EnumerateFiles(directory).Where(IsConfig);
        var arguments = configs.Select(path => "/analyzerconfig:" + path).Append("/nostdlib").Append(Path.Combine(directory, "Marker.cs")).ToList();
        var invocation = CompilerArguments.Read(new CompilerBuildOutput(Path.Combine(directory, "App.csproj"), arguments, Path.Combine(directory, "obj"), []));
        var rootPath = Path.Combine(directory, "severity.rules");

        return (invocation, new RootConfig(File.ReadAllText(rootPath), directory, rootPath));
    }

    private static bool IsConfig(string path) =>
        path.EndsWith(".rules", StringComparison.Ordinal) || path.EndsWith(".globalconfig", StringComparison.Ordinal);

    [GeneratedRegex(@"^dotnet_diagnostic\.(?<id>S\d+)\.severity = error$", RegexOptions.Multiline)]
    private static partial Regex SonarTurnedOn();
}
