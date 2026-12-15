using Core.Tests.Architecture.CodeRules;

namespace Core.Tests.Architecture.Boundaries;

/// <summary>
/// No identifier of a category, of an axis, of a reason or of a version is in the code, with fixtures that name them as text, in a list, as members of a type, in a comment and in the
/// name of the file.
/// </summary>
public sealed class TaxonomyIdentifierTests
{
    [Fact]
    public void NoTaxonomyIdentifierAppearsInTheCode()
    {
        var identifiers = TaxonomyIdentifierRules.Identifiers();
        var paths = TaxonomyIdentifierRules.ProductionPaths();

        var violations = TaxonomyIdentifierRules.Check(paths, identifiers);

        Assert.Superset(
            new HashSet<string>(
                ["zqx-cat-a", "zqx-cat-c", "zqx-eixo", "zqx-tipo-n", "zqx-escala", "ensaio-1", "zqx-segunda-1", "contexto-insuficiente", "fora-da-taxonomia", "zqx-ilegivel"]),
            identifiers.ToHashSet());
        Assert.Superset(new HashSet<string>([".cs", ".razor", ".sql"]), paths.Select(Path.GetExtension).ToHashSet()!);
        Assert.Empty(violations);
    }

    [Theory]
    [InlineData("NamesTheCategories.cs", new[] { 5, 7, 11, 12, 15 })]
    [InlineData("NamesTheReasonsAndTheVersion.cs", new[] { 5, 7, 11, 15 })]
    [InlineData("ZqxTipoKCounter.cs", new[] { 1 })]
    public void AnIdentifierWrittenInAnyFormIsRefused(string file, int[] lines)
    {
        var fixture = Path.Combine(SourceTree.FixturesDirectory, "taxonomy-identifier", file);

        var violations = TaxonomyIdentifierRules.Check([fixture], TaxonomyIdentifierRules.Identifiers());

        Assert.Equal(lines, violations.Select(violation => violation.Line));
    }
}
