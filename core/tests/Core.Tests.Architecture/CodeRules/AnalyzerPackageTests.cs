namespace Core.Tests.Architecture.CodeRules;

/// <summary>
/// The analyzers of each production build come from the SDK or from accepted packages pinned by the lock, and the banned-symbol
/// diagnostic only from the pinned package; a fixture brings a package off the list and one that takes the pinned name.
/// </summary>
public sealed class AnalyzerPackageTests
{
    public static TheoryData<string> ProductionProjectNames() =>
        [.. SourceTree.ProductionProjects().Select(project => project.ModuleName)];

    [Theory]
    [MemberData(nameof(ProductionProjectNames))]
    public void ProductionAnalyzersComeFromTheSdkOrFromAcceptedPackagesPinnedByTheLock(string projectName)
    {
        var project = SourceTree.ProductionProject(projectName);

        var violations = AnalyzerPackageRules.CheckPackages(CompilerInvocation.Of(project.Path), LockOf(project.DirectoryPath));

        Assert.Empty(violations);
    }

    [Theory]
    [MemberData(nameof(ProductionProjectNames))]
    public void BannedSymbolOfAProductionBuildComesOnlyFromThePinnedPackage(string projectName)
    {
        var project = SourceTree.ProductionProject(projectName);

        var violations = AnalyzerPackageRules.CheckBannedSymbolEmitter(CompilerInvocation.Of(project.Path), LockOf(project.DirectoryPath));

        Assert.Empty(violations);
    }

    private static string LockOf(string projectDirectory) => Path.Combine(projectDirectory, "packages.lock.json");
}
