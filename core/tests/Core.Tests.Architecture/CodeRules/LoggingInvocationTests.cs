namespace Core.Tests.Architecture.CodeRules;

/// <summary>What the compiler is given for each production project keeps the banned-symbol diagnostic an error, with a fixture for each way of lowering it.</summary>
public sealed class LoggingInvocationTests
{
    public static TheoryData<string> ProductionProjectNames() =>
        [.. SourceTree.ProductionProjects().Select(project => project.ModuleName)];

    [Theory]
    [MemberData(nameof(ProductionProjectNames))]
    public void ProductionProjectKeepsTheBannedSymbolAnErrorOnEverySource(string projectName)
    {
        var invocation = CompilerInvocation.Of(SourceTree.ProductionProject(projectName).Path);

        var violations = LoggingInvocationRules.Check(invocation);

        Assert.NotEmpty(invocation.Sources);
        Assert.Empty(violations);
    }
}
