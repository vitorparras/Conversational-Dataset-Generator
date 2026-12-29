using System.Text;
using Core.Export.Auditing;
using Core.Export.Tests.Writing;
using Core.Ingestion.Contracts.Residue;
using static Core.Export.Tests.Auditing.Auditing;

namespace Core.Export.Tests.Auditing;

/// <summary>A model declared in the manifest has the form of an address, and only it, in its field and as the items keep it, stops nothing.</summary>
public sealed class ManifestModelTests
{
    private const string Manifest = "manifesto.json";
    private const string OtherModel = "pt_core_news_lg@3.7.12";

    /// <summary>The two versions a set goes through when its items were read by one and by the other.</summary>
    [Fact]
    public void EveryModelTheItemsKeepIsListedAndStopsNothing()
    {
        var items = DatasetCase.Content.Items;
        var content = DatasetCase.Content with { Items = [items[0], items[1] with { ModelVersion = OtherModel }, items[2]] };
        var manifest = DatasetCase.ManifestOf(content);

        var report = Report(Kept(DatasetCase.Model, OtherModel), new AuditedFile(manifest.Name, manifest.Content));

        // The numbers of the other version are also read as a day, a month and a year, which only warns.
        Assert.Equal(
            [(ResidueKind.Contact, false), (ResidueKind.Date, false), (ResidueKind.Contact, false)],
            report.Findings.Select(finding => (finding.Kind, finding.Blocks)));
        Assert.False(report.Blocks);
    }

    [Fact]
    public void ModelNoItemKeepsBlocksBesideOneThatAnItemKeeps()
    {
        var file = Declared($"""["{DatasetCase.Model}","{OtherModel}"]""");

        var blocking = Assert.Single(Report(Kept(DatasetCase.Model), file).Findings, finding => finding.Blocks);

        Assert.Equal(OtherModel, AuditedTexts.Of(file)[blocking.Part].Text);
        Assert.Equal(2, Report(Nothing, file).Findings.Count(finding => finding.Blocks));
    }

    /// <summary>The very text the field takes, anywhere else, is an address as any other.</summary>
    [Theory]
    [InlineData(Manifest, """{"modelo":["*"]}""")]
    [InlineData(Manifest, """{"recorte":{"modelo":["*"]}}""")]
    [InlineData(Manifest, """{"versoes":{"nucleo":"*"}}""")]
    [InlineData(Manifest, """{"versoes":{"sanitizacao":["*"]}}""")]
    [InlineData(Manifest, """{"versoes":{"modelo":[],"sanitizacao":["*"]}}""")]
    [InlineData(Manifest, """{"versoes":{"modelo":[]},"fora":[["*"]]}""")]
    [InlineData(Manifest, """{"versoes":{"modelo":[["*"]]}}""")]
    [InlineData(Manifest, """{"versoes":{"modelo":{"*":1}}}""")]
    [InlineData(Manifest, """{"versoes":{"modelo":{"zqx":"*"}}}""")]
    [InlineData(Manifest, """{"versoes":{"modelo":[]}} [[["*"]]]""")]
    [InlineData(Manifest, """{"fora":{"versoes":{"modelo":["*"]}}}""")]
    [InlineData("campanha.json", """{"versoes":{"modelo":["*"]}}""")]
    [InlineData("itens.jsonl", """{"codigo":"ZQXABCDEFGHJKLMN","texto":"*"}""")]
    [InlineData("ficha.md", "*")]
    public void SameTextInAnyOtherPlaceBlocks(string name, string written)
    {
        var file = File(name, written.Replace("*", DatasetCase.Model, StringComparison.Ordinal));

        var finding = Assert.Single(Report(Kept(DatasetCase.Model), file).Findings);

        Assert.Equal((ResidueKind.Contact, true), (finding.Kind, finding.Blocks));
    }

    /// <summary>Kept with an item or not, what is not a name and a version of three numbers is an address.</summary>
    [Theory]
    [InlineData("zqx@192.0.2.1")]
    [InlineData("zqx@3.8")]
    [InlineData("zqx@3.8.0rc1")]
    [InlineData("zqx@exemplo.invalid")]
    [InlineData("zqx@um.exemplo.invalid")]
    [InlineData("zqx 3.8.0 zqx@3.8.0")]
    public void VersionOfAnotherFormBlocksEvenWhenAnItemKeepsIt(string model)
    {
        var file = Declared($"""["{model}"]""");

        Assert.Contains(Report(Kept(model), file).Findings, finding => finding is { Kind: ResidueKind.Contact, Blocks: true });
    }

    [Fact]
    public void OnlyTheContactIsExcusedInTheField()
    {
        var known = Kept(DatasetCase.Model, Document) with { Names = new Dictionary<string, IReadOnlyCollection<string>> { [Item] = [DatasetCase.Model] } };

        var findings = Report(known, Declared($"""["{DatasetCase.Model}","{Document}"]""")).Findings;

        Assert.Equal(
            [(ResidueKind.Contact, false), (ResidueKind.Document, true), (ResidueKind.MapName, true)],
            findings.Select(finding => (finding.Kind, finding.Blocks)).OrderBy(finding => finding.Kind.ToString(), StringComparer.Ordinal));
    }

    [Fact]
    public void ModelIsReadInItsFieldWhateverComesBeforeIt()
    {
        var file = File(Manifest, $$$"""{"recorte":{"dominio":"zqx","lista":[{"a":{"b":["c"]}}]},"versoes":{"nucleo":"9.9.9","modelo":["{{{DatasetCase.Model}}}"],"itens":1}}""");

        Assert.Equal([DatasetCase.Model], AuditedTexts.Of(file).Where(text => text.IsModel).Select(text => text.Text));
        Assert.False(Report(Kept(DatasetCase.Model), file).Blocks);
    }

    private static AuditKnowledge Kept(params string[] models) => Nothing with { Models = models };

    private static AuditedFile Declared(string models) => new(Manifest, Encoding.UTF8.GetBytes("{\"versoes\":{\"modelo\":" + models + "}}"));
}
