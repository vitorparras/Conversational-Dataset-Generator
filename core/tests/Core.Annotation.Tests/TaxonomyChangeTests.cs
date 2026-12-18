using System.Text;
using System.Text.Json.Nodes;
using Core.Tests.Support.Annotation;

namespace Core.Annotation.Tests;

/// <summary>
/// What a new version of the taxonomy must declare of what changed since the last one recorded: nothing of a category added or of a caption rewritten, and the kind of the change of
/// each category gone or with another definition, includes or excludes. The versions compared are the first rehearsal file and the same file rewritten by the case.
/// </summary>
public sealed class TaxonomyChangeTests
{
    private const string Previous = "ensaio-1";

    private const string Gone = "categoria 'zqx-cat-b' sumiu desde a versão 'ensaio-1'; declare-a em \"changes\" como 'removida' ou 'dividida'";

    private const string Rewritten =
        "categoria 'zqx-cat-b' mudou de definição, \"includes\" ou \"excludes\" desde a versão 'ensaio-1'; declare-a em \"changes\" como 'esclarecida', 'redefinida' ou 'dividida'";

    private const string Unchanged = "categoria 'zqx-cat-b' está em \"changes\", mas não mudou nem sumiu desde a versão 'ensaio-1'; tire-a de lá";

    [Fact]
    public void AddedCategoryPasses()
    {
        var defects = DefectsAfter(file =>
        {
            var added = file["categories"]![2]!.DeepClone();
            (added["id"], added["key"]) = ("zqx-cat-nova", "9");
            file["categories"]!.AsArray().Add(added);
        });

        Assert.Empty(defects);
    }

    /// <summary>The key and the place of a category are no more its definition than its caption is.</summary>
    [Fact]
    public void ChangedCaptionPasses()
    {
        var defects = DefectsAfter(file => (CategoryB(file)["label"], CategoryB(file)["key"]) = ("zqx outro rótulo", "9"));

        Assert.Empty(defects);
    }

    [Theory]
    [InlineData("definition")]
    [InlineData("includes")]
    [InlineData("excludes")]
    public void UndeclaredRedefinitionIsNamed(string member)
    {
        var defects = DefectsAfter(file => Rewrite(file, member));

        Assert.Equal([Rewritten], defects);
    }

    [Fact]
    public void RemovedCategoryIsNamed() => Assert.Equal([Gone], DefectsAfter(Remove));

    /// <summary>A change of each kind is declared: what was rewritten is clarified, redefined or divided, and what is gone is removed or divided.</summary>
    [Theory]
    [InlineData("esclarecida", false)]
    [InlineData("redefinida", false)]
    [InlineData("dividida", false)]
    [InlineData("removida", true)]
    [InlineData("dividida", true)]
    public void DeclaredChangePasses(string kind, bool gone) => Assert.Empty(DefectsAfter(file => Declare(gone ? Remove : Rewrite, file, kind)));

    [Theory]
    [InlineData("removida", false, Rewritten)]
    [InlineData("esclarecida", true, Gone)]
    [InlineData("redefinida", true, Gone)]
    public void DeclaredKindThatDoesNotMatchIsRefused(string kind, bool gone, string defect) =>
        Assert.Equal([defect], DefectsAfter(file => Declare(gone ? Remove : Rewrite, file, kind)));

    [Fact]
    public void DeclaredChangeOfACategoryThatDidNotChangeIsRefused() => Assert.Equal([Unchanged], DefectsAfter(file => Declare(_ => { }, file, "redefinida")));

    [Fact]
    public void DeclaredChangeOfACategoryThePreviousVersionDidNotHaveIsRefused()
    {
        var defects = DefectsAfter(file => file["changes"] = Changes(("zqx-cat-nunca", "removida")));

        Assert.Contains("categoria 'zqx-cat-nunca' está em \"changes\"", Assert.Single(defects), StringComparison.Ordinal);
    }

    [Fact]
    public void EveryChangeIsNamedAtOnce()
    {
        var defects = DefectsAfter(file =>
        {
            Remove(file);
            file["categories"]![0]!["definition"] = "zqx outra definição";
        });

        Assert.Equal(["'zqx-cat-a'", "'zqx-cat-b'"], defects.Select(defect => defect.Split(' ')[1]));
    }

    [Fact]
    public void DomainWithoutAnnotationOwesNoDeclarationButKeepsTheOneItMakesTrue()
    {
        Assert.Empty(DefectsAfter(Remove, annotated: false));
        Assert.Equal([Unchanged], DefectsAfter(file => Declare(_ => { }, file, "redefinida"), annotated: false));
    }

    /// <summary>A version recorded before the digests cannot be compared: with an annotation in the domain the start says which version it is and how to go on, and with none it goes on.</summary>
    [Fact]
    public void PreviousVersionWithoutDigestsIsNamedOnlyWhenTheDomainHasAnAnnotation()
    {
        var next = Read(Remove);

        Assert.Equal(
            ["a versão gravada 'ensaio-1' ainda não tem o resumo das categorias, e o domínio já tem anotação; suba uma vez com o arquivo dela, e depois com o da versão 'ensaio-2'"],
            TaxonomyComparison.DefectsOf(next, Previous, previousDigests: null, annotated: true));
        Assert.Empty(TaxonomyComparison.DefectsOf(next, Previous, previousDigests: null, annotated: false));
    }

    /// <summary>The digest goes to the database and is compared at a start of another release, so the way it is made is fixed here: made elsewhere, over the same text.</summary>
    [Fact]
    public void DigestOfACategoryIsTheOneOfItsDefinitionItsIncludesAndItsExcludes()
    {
        var category = new TaxonomyCategory("zqx-cat-a", "zqx rótulo", "zqx definição", ["zqx um", "zqx dois"], [], "1");

        var digests = TaxonomyComparison.DigestsOf(new Taxonomy("ensaio-1", [category, category with { Id = "zqx-cat-b", Parent = "zqx-cat-a" }], [], []));

        Assert.Equal("zqx-cat-a=e1a4fd11641ce0a918e32cc4ba0be14b74f87ce49fabb6fb05fd5f15c28fa897\nzqx-cat-b=e1a4fd11641ce0a918e32cc4ba0be14b74f87ce49fabb6fb05fd5f15c28fa897", digests);
    }

    [Theory]
    [InlineData("""[{"category":"zqx-cat-b","kind":"mudada"}]""", "$.changes[0].kind")]
    [InlineData("""[{"category":"zqx-cat-b","kind":1}]""", "$.changes[0].kind")]
    [InlineData("""[{"category":"zqx-cat-b"}]""", "$.changes[0]")]
    [InlineData("""[{"category":"zqx-cat-b","kind":"removida","zqx":1}]""", "$.changes[0].zqx")]
    [InlineData("[null]", "null no lugar de uma categoria, de um eixo ou de um item de lista")]
    [InlineData("""[{"category":"Zqx","kind":"removida"}]""", "mudança da categoria 'Zqx' fora da forma")]
    [InlineData("""[{"category":"zqx-cat-b","kind":"removida"},{"category":"zqx-cat-b","kind":"dividida"}]""", "identificador de mudança da categoria repetido: 'zqx-cat-b'")]
    [InlineData("""[{"category":"zqx-cat-b","kind":"removida, redefinida"}]""", "mudança da categoria 'zqx-cat-b' com mais de um tipo")]
    [InlineData("""[{"category":"zqx-cat-b","kind":"esclarecida, redefinida"}]""", "mudança da categoria 'zqx-cat-b' com mais de um tipo")]
    public void DeclarationWrittenWrongIsADefectOfTheFile(string changes, string defect)
    {
        var file = First();
        file["changes"] = JsonNode.Parse(changes);

        var reading = TaxonomyFile.Read(Encoding.UTF8.GetBytes(file.ToJsonString()));

        Assert.Null(reading.Taxonomy);
        Assert.Contains(defect, Assert.Single(reading.Defects), StringComparison.Ordinal);
    }

    private static IReadOnlyList<string> DefectsAfter(Action<JsonNode> rewrite, bool annotated = true) =>
        TaxonomyComparison.DefectsOf(Read(rewrite), Previous, TaxonomyComparison.DigestsOf(Read(file => file["version"] = Previous)), annotated);

    private static Taxonomy Read(Action<JsonNode> rewrite)
    {
        var file = First();
        file["version"] = "ensaio-2";
        rewrite(file);
        var reading = TaxonomyFile.Read(Encoding.UTF8.GetBytes(file.ToJsonString()));
        Assert.Empty(reading.Defects);
        return reading.Taxonomy!;
    }

    private static JsonNode First() => JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, RehearsalFolders.First, "zqx-domain-a.json")))!;

    private static JsonNode CategoryB(JsonNode file) => file["categories"]!.AsArray().Single(category => (string?)category!["id"] == "zqx-cat-b")!;

    private static void Remove(JsonNode file) => file["categories"]!.AsArray().Remove(CategoryB(file));

    private static void Rewrite(JsonNode file) => Rewrite(file, "definition");

    private static void Rewrite(JsonNode file, string member) => CategoryB(file)[member] = member == "definition" ? "zqx outra definição" : new JsonArray("zqx outro caso");

    private static void Declare(Action<JsonNode> change, JsonNode file, string kind)
    {
        change(file);
        file["changes"] = Changes(("zqx-cat-b", kind));
    }

    private static JsonArray Changes(params (string Category, string Kind)[] declared) =>
        [.. declared.Select(one => new JsonObject { ["category"] = one.Category, ["kind"] = one.Kind })];
}
