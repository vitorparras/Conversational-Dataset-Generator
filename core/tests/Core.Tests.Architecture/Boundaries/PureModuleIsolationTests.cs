using Core.Tests.Architecture.CodeRules;

namespace Core.Tests.Architecture.Boundaries;

/// <summary>The agreement only does arithmetic and the export only says what leaves: with no project and no package of their own, neither the database nor the text can reach them.</summary>
public sealed class PureModuleIsolationTests
{
    [Theory]
    [InlineData("Core.Agreement")]
    [InlineData("Core.Export")]
    public void PureModuleKnowsNeitherTheDatabaseNorTheText(string module) => Assert.Empty(Reached(module));

    [Fact]
    public void ProjectsAndPackagesOfAModuleAreSeen()
    {
        var reached = Reached("Core.Persistence");

        Assert.Superset(new HashSet<string> { "Npgsql", "Core.Platform" }, reached);
    }

    private static HashSet<string> Reached(string module)
    {
        var project = SourceTree.ProductionProject(module);
        var packages = project.Document.Descendants("PackageReference").Select(package => package.Attribute("Include")!.Value);
        return [.. CompilerInvocation.Of(project.Path).ProjectReferences, .. packages];
    }
}
