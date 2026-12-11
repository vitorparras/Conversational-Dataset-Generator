namespace Core.Tests.Architecture.CodeRules;

/// <summary>No analyzer is silenced in production, in code, in what the build generates or on the compiler command line; the banned-symbol note of a log message class is judged elsewhere.</summary>
public sealed class ProductionSuppressionTests
{
    private const string Fixtures = "production-suppression";

    public static TheoryData<string> ProductionProjectNames() =>
        [.. SourceTree.ProductionProjects().Select(project => project.ModuleName)];

    [Theory]
    [MemberData(nameof(ProductionProjectNames))]
    public void ProductionProjectSilencesNothingByPragmaOrAttributeInItsSourcesOrGeneratedFiles(string projectName)
    {
        var invocation = CompilerInvocation.Of(SourceTree.ProductionProject(projectName).Path);

        var violations = ProductionSuppressionRules.CheckSources([.. invocation.SourceFiles, .. invocation.GeneratedFiles]);

        Assert.Empty(violations);
    }

    [Theory]
    [MemberData(nameof(ProductionProjectNames))]
    public void ProductionProjectSilencesNoAnalyzerOnTheCommandLine(string projectName)
    {
        var invocation = CompilerInvocation.Of(SourceTree.ProductionProject(projectName).Path);

        var violations = ProductionSuppressionRules.CheckOptions(invocation);

        Assert.Empty(violations);
    }

    [Theory]
    [MemberData(nameof(ProductionProjectNames))]
    public void ProductionProjectProducesOnlyKnownGeneratedFiles(string projectName)
    {
        var invocation = CompilerInvocation.Of(SourceTree.ProductionProject(projectName).Path);

        Assert.Empty(BuildOutputRules.CheckGeneratedFiles(invocation));
    }

    [Theory]
    [MemberData(nameof(ProductionProjectNames))]
    public void ProductionProjectCarriesOnlySdkSuppressors(string projectName)
    {
        var invocation = CompilerInvocation.Of(SourceTree.ProductionProject(projectName).Path);

        Assert.Empty(BuildOutputRules.CheckSuppressors(invocation));
    }

    [Fact]
    public void ClassOfGeneratedLogMessagesWithTheBannedSymbolNoteIsAccepted()
    {
        var fixture = SourceTree.Fixture(Path.Combine("logging-suppression", "ProperLogMessages.cs"));

        Assert.Empty(ProductionSuppressionRules.CheckSources([fixture]));
    }

    [Theory]
    [InlineData("PragmaDisableS1227.cs")]
    [InlineData("SuppressMessageOnS1144.cs")]
    public void SuppressionInCodeIsRefused(string fixtureFile)
    {
        var fixture = SourceTree.Fixture(Path.Combine(Fixtures, fixtureFile));

        var violations = ProductionSuppressionRules.CheckSources([fixture]);

        Assert.NotEmpty(violations);
    }
}
