using Core.Tests.Architecture.CodeRules;

namespace Core.Tests.Architecture.Boundaries;

/// <summary>The agreement only does arithmetic, with no project and no package of its own. The export says what leaves and reads its bytes, by contracts alone: neither the database nor the network can reach it.</summary>
public sealed class PureModuleIsolationTests
{
    [Fact]
    public void AgreementKnowsNeitherTheDatabaseNorTheText() => Assert.Empty(Reached("Core.Agreement"));

    [Fact]
    public void ExportReachesContractsAndThePlatformAlone() =>
        Assert.Equal(new HashSet<string> { "Core.Boundary.Contracts", "Core.Ingestion.Contracts", "Core.Platform" }, Reached("Core.Export"));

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
