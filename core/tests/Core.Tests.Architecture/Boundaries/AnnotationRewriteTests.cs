using Core.Tests.Architecture.CodeRules;

namespace Core.Tests.Architecture.Boundaries;

/// <summary>No code of any project rewrites an annotation, whatever the change of the taxonomy declared: what a new version brings never reaches the labels already recorded.</summary>
public sealed class AnnotationRewriteTests
{
    private const string Fixtures = "annotation-rewrite";

    [Fact]
    public void NoStatementRewritesALabel()
    {
        var violations = AnnotationRewriteRules.Check(SourceTree.ProductionFiles(), AnnotationRewriteRules.ProductionScripts());

        Assert.Empty(violations);
    }

    /// <summary>What the rule reads is every project of the production, the code that writes the annotation and the script that creates its table among it.</summary>
    [Fact]
    public void EveryProjectAndEveryScriptAreRead()
    {
        var files = SourceTree.ProductionFiles();
        var folders = Directory.EnumerateDirectories(Path.Combine(SourceTree.CoreRoot, "src")).Where(folder => Directory.EnumerateFiles(folder, "*.csproj").Any());

        Assert.All(folders, folder => Assert.Contains(files, file => file.Path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)));
        Assert.Contains(files, file => file.Text.Contains("INSERT INTO content.annotation (", StringComparison.Ordinal));
        Assert.Contains(AnnotationRewriteRules.ProductionScripts(), script => File.ReadAllText(script).Contains("create_content_table('annotation'", StringComparison.Ordinal));
    }

    [Fact]
    public void EveryWayOfChangingTheTableIsRefusedInTheCode()
    {
        var fixture = SourceTree.Fixture(Path.Combine(Fixtures, "RewritesALabel.cs"));

        var lines = AnnotationRewriteRules.Check([fixture], []).Select(violation => violation.Line).Order();

        Assert.Equal([5, 7, 9, 13, 15, 17, 22], lines);
    }

    [Fact]
    public void EveryWayOfChangingTheTableIsRefusedInAScript()
    {
        var fixture = Path.Combine(SourceTree.FixturesDirectory, Fixtures, "rewrites-a-label.sql");

        var lines = AnnotationRewriteRules.Check([], [fixture]).Select(violation => violation.Line);

        Assert.Equal([2, 7], lines);
    }

    [Fact]
    public void AppendReadAnotherTableAndASentenceAreNotARewrite()
    {
        var fixture = SourceTree.Fixture(Path.Combine(Fixtures, "OnlyReadsAndAppends.cs"));

        Assert.Empty(AnnotationRewriteRules.Check([fixture], []));
    }
}
