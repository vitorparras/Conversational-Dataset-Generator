namespace Core.Tests.Architecture.CodeRules;

/// <summary>The projects of one restore run in parallel, so no file of the restore may belong to more than one of them.</summary>
[Trait("Category", "ProductionCanary")]
public sealed class MsBuildRunTests
{
    [Fact]
    public void RestoreOfAProjectWithReferencesWritesNoLockFileThatItsProjectsShare()
    {
        using var scratch = ScratchDirectory.Create();
        var run = new MsBuildRun(SourceTree.ProductionProject("Core.Ingestion").Path, scratch.Path, null);

        _ = run.Execute("-t:Restore").OutputOfSuccess("The restore of Core.Ingestion");

        Assert.Empty(Directory.EnumerateFiles(scratch.Path, "packages.lock.json", SearchOption.AllDirectories));
    }
}
