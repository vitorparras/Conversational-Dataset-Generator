using Core.Tests.Architecture.CodeRules;

namespace Core.Tests.Architecture.Boundaries;

/// <summary>No identifier of a category or of an axis is in the code, with a fixture that names them as text, in a list, as members of a type and in a comment.</summary>
public sealed class TaxonomyIdentifierTests
{
    [Fact]
    public void NoTaxonomyIdentifierAppearsInTheCode()
    {
        var identifiers = TaxonomyIdentifierRules.Identifiers();
        var paths = TaxonomyIdentifierRules.ProductionPaths();

        var violations = TaxonomyIdentifierRules.Check(paths, identifiers);

        Assert.Superset(new HashSet<string>(["zqx-cat-a", "zqx-cat-c", "zqx-eixo", "zqx-tipo-n", "zqx-escala"]), identifiers.ToHashSet());
        Assert.Superset(new HashSet<string>([".cs", ".razor", ".sql"]), paths.Select(Path.GetExtension).ToHashSet()!);
        Assert.Empty(violations);
    }

    [Fact]
    public void AnIdentifierWrittenInAnyFormIsRefused()
    {
        var fixture = Path.Combine(SourceTree.FixturesDirectory, "taxonomy-identifier", "NamesTheCategories.cs");

        var violations = TaxonomyIdentifierRules.Check([fixture], TaxonomyIdentifierRules.Identifiers());

        Assert.Equal([5, 7, 11, 12, 15], violations.Select(violation => violation.Line));
    }
}
