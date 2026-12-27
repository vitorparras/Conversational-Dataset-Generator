using Core.Tests.Architecture.CodeRules;

namespace Core.Tests.Architecture.Boundaries;

/// <summary>The agreement only does arithmetic, with no project and no package of its own. The export says what leaves, measures it and reads its bytes, by contracts and that arithmetic alone: neither the database nor the network can reach it.</summary>
public sealed class PureModuleIsolationTests
{
    private static readonly HashSet<string> ArithmeticAndJson =
    [
        "Core.Agreement", "System", "System.Collections.Generic", "System.Collections.ObjectModel", "System.Linq", "System.Numerics", "System.Reflection", "System.Runtime.CompilerServices",
        "System.Runtime.Versioning", "System.Security.Cryptography", "System.Text", "System.Text.Json", "System.Text.Json.Serialization",
    ];

    [Fact]
    public void AgreementKnowsNeitherTheDatabaseNorTheText() => Assert.Empty(Reached("Core.Agreement"));

    [Fact]
    public void AgreementUsesArithmeticAndJsonAlone()
    {
        var files = FilesOf("Core.Agreement");

        Assert.Empty(NamespaceUseRules.Unbound(files));
        Assert.Subset(ArithmeticAndJson, NamespaceUseRules.UsedBy(files).ToHashSet());
    }

    [Fact]
    public void NetworkOfAModuleIsSeen() => Assert.Contains("System.Net.Http", NamespaceUseRules.UsedBy(FilesOf("Core.Boundary")));

    [Fact]
    public void ExportReachesContractsThePlatformAndTheAgreementAlone() =>
        Assert.Equal(new HashSet<string> { "Core.Agreement", "Core.Boundary.Contracts", "Core.Ingestion.Contracts", "Core.Platform" }, Reached("Core.Export"));

    [Fact]
    public void ProjectsAndPackagesOfAModuleAreSeen()
    {
        var reached = Reached("Core.Persistence");

        Assert.Superset(new HashSet<string> { "Npgsql", "Core.Platform" }, reached);
    }

    private static IReadOnlyList<SourceFile> FilesOf(string module)
    {
        var invocation = CompilerInvocation.Of(SourceTree.ProductionProject(module).Path);
        return [.. invocation.SourceFiles, .. invocation.BuildAddedFiles];
    }

    private static HashSet<string> Reached(string module)
    {
        var project = SourceTree.ProductionProject(module);
        var packages = project.Document.Descendants("PackageReference").Select(package => package.Attribute("Include")!.Value);
        return [.. CompilerInvocation.Of(project.Path).ProjectReferences, .. packages];
    }
}
