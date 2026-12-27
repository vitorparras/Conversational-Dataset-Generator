using Core.Export.Writing;
using static Core.Export.Tests.Writing.DatasetCase;

namespace Core.Export.Tests.Writing;

/// <summary>What the file says of the campaign and of the version of the taxonomy.</summary>
public sealed class DatasetCampaignFileTests
{
    [Fact]
    public void DrawWithAnItemMissingSaysItIsNotRedoneFromTheFileAndHowManyAreMissing() =>
        Assert.Contains(
            """
            "sorteio":{"pelo_codigo":true,"refaz_so_com_o_arquivo":false,"itens_sorteados":6,"itens_que_faltam":2,"faltam_por_motivo":[{"motivo":"condição de uso mais restrita que a do contrato","itens":1},{"motivo":"sem conteúdo disponível","itens":1}]}
            """,
            TextOf(Content, "campanha.json"),
            StringComparison.Ordinal);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DrawWithNothingMissingIsRedoneOnlyWhenItWasMadeByTheCodes(bool byCode)
    {
        var draw = ObjectOf(Whole with { Campaign = Whole.Campaign with { IsDrawnByCode = byCode } }, "campanha.json")["sorteio"]!;

        Assert.Equal((byCode, 0), ((bool)draw["refaz_so_com_o_arquivo"]!, (int)draw["itens_que_faltam"]!));
        Assert.Empty(draw["faltam_por_motivo"]!.AsArray());
    }

    [Fact]
    public void DrawnItemsLeaveWithWhoHadReadThemAndPeopleWithWhetherTheyLeft()
    {
        var campaign = ObjectOf(Content, "campanha.json");

        Assert.Equal("""{"codigo":"ZQX9","ja_lido_por":["ZQA-222","ZQB-333"],"conteudo_repetido":true}""", campaign["itens"]!.AsArray()[^1]!.ToJsonString());
        Assert.Equal("""[{"codigo":"ZQA-222","saiu":false},{"codigo":"ZQB-333","saiu":true}]""", campaign["pessoas"]!.ToJsonString());
        Assert.Equal("5eed00", (string?)campaign["semente"]);
    }

    [Theory]
    [InlineData("ZQX9")]
    [InlineData(Undecidable)]
    [InlineData(Emptied)]
    public void DrawThatDoesNotAddUpToWhatTheSelectionTellsIsNotWritten(string absent)
    {
        var content = Content with { Campaign = Content.Campaign with { Drawn = [.. Content.Campaign.Drawn.Where(item => item.Code != absent)] } };

        _ = Assert.Throws<ArgumentException>(() => DatasetWriter.Of(content));
    }

    [Fact]
    public void TaxonomyLeavesWholeButForTheWithdrawnExamplesWhichAreCounted()
    {
        var text = TextOf(Content, "taxonomia.json");
        var taxonomy = ObjectOf(Content, "taxonomia.json");

        Assert.DoesNotMatch("EXEMPLO_[123]", text);
        Assert.Contains("DEFINIÇÃO_A", text, StringComparison.Ordinal);
        Assert.Equal("""["EXEMPLO_4"]""", taxonomy["categories"]![1]!["includes"]!.ToJsonString());
        Assert.Equal("ROTULO_MOTIVO", (string?)taxonomy["undecided_reasons"]![0]!["label"]);
        Assert.Equal("""[{"categoria":"zqx-cat-a","exemplos":3}]""", taxonomy["exemplos_retirados"]!.ToJsonString());
    }
}
