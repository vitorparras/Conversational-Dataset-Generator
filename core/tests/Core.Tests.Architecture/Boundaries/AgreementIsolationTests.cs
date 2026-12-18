using Core.Tests.Architecture.CodeRules;

namespace Core.Tests.Architecture.Boundaries;

/// <summary>The module of the agreement only does arithmetic: with no project and no package of its own, neither the database nor the text can reach it.</summary>
public sealed class AgreementIsolationTests
{
    [Fact]
    public void AgreementKnowsNeitherTheDatabaseNorTheText() => Assert.Empty(Reached("Core.Agreement"));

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
