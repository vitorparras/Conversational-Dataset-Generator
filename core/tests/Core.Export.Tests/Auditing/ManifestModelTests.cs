using Core.Export.Auditing;
using Core.Export.Tests.Writing;
using Core.Ingestion.Contracts.Residue;
using static Core.Export.Tests.Auditing.Auditing;

namespace Core.Export.Tests.Auditing;

/// <summary>A model has no form of an address and stops nothing, with no exception for its field: an address there is found as anywhere else (decision 0119).</summary>
public sealed class ManifestModelTests
{
    private const string Manifest = "manifesto.json";
    private const string InField = """{"versoes":{"modelo":["*"]}}""";
    private const string OtherModel = "pt_core_news_lg@3.7.12";

    /// <summary>The two versions a set goes through when its items were read by one and by the other.</summary>
    [Fact]
    public void EveryModelTheItemsKeepIsListedAndStopsNothing()
    {
        var items = DatasetCase.Content.Items;
        var manifest = DatasetCase.ManifestOf(DatasetCase.Content with { Items = [items[0], items[1] with { ModelVersion = OtherModel }, items[2]] });
        var file = new AuditedFile(manifest.Name, manifest.Content);

        // The numbers of the other version are read as a day, a month and a year, which only warns.
        var finding = Assert.Single(Report(Nothing, file).Findings);

        Assert.Equal((ResidueKind.Date, false), (finding.Kind, finding.Blocks));
        Assert.Equal([OtherModel, DatasetCase.Model], AuditedTexts.Of(file).Select(text => text.Text).Where(text => text is OtherModel or DatasetCase.Model));
    }

    [Theory]
    [InlineData(Manifest, InField)]
    [InlineData(Manifest, """{"versoes":{"nucleo":"*"}}""")]
    [InlineData("campanha.json", InField)]
    [InlineData("itens.jsonl", """{"codigo":"ZQXABCDEFGHJKLMN","texto":"*"}""")]
    [InlineData("ficha.md", "*")]
    public void ModelStopsNothingInAnyPlaceAndAnAddressThereDoes(string name, string written)
    {
        Assert.Empty(Report(Nothing, With(name, written, DatasetCase.Model)).Findings);

        var finding = Assert.Single(Report(Nothing, With(name, written, "zqx@exemplo.invalid")).Findings);
        Assert.Equal((ResidueKind.Contact, true), (finding.Kind, finding.Blocks));
    }

    [Theory]
    [InlineData("zqx@um.exemplo.invalid", ResidueKind.Contact)]
    [InlineData("zqx@exemplo_zqx.invalid2x", ResidueKind.Contact)]
    [InlineData(Document, ResidueKind.Document)]
    public void WhatIsNoModelBlocksInTheFieldOfTheModels(string text, ResidueKind kind)
    {
        var finding = Assert.Single(Report(Nothing, With(Manifest, InField, text)).Findings);

        Assert.Equal((kind, true), (finding.Kind, finding.Blocks));
    }

    [Fact]
    public void NameOfTheMapBlocksInTheFieldOfTheModels()
    {
        var known = Nothing with { Names = new Dictionary<string, IReadOnlyCollection<string>> { [Item] = [DatasetCase.Model] } };

        var finding = Assert.Single(Report(known, With(Manifest, InField, DatasetCase.Model)).Findings);

        Assert.Equal((ResidueKind.MapName, true), (finding.Kind, finding.Blocks));
    }

    /// <summary>What a name, an at sign and a version of another form cost, as the decision 0119 declares: the numbered address passes there too.</summary>
    [Theory]
    [InlineData("zqx@192.0.2.1")]
    [InlineData("zqx@3.8")]
    [InlineData("zqx@3.8.0rc1")]
    public void NumbersAfterTheAtSignStopNothing(string text) => Assert.False(Report(Nothing, With(Manifest, InField, text)).Blocks);

    private static AuditedFile With(string name, string written, string text) => File(name, written.Replace("*", text, StringComparison.Ordinal));
}
