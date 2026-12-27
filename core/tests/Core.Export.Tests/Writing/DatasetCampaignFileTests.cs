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
            "sorteios":[{"tipo":"inicial","semente":"5eed00","refaz_so_com_o_arquivo":false,"motivo":"falta item sorteado"}],"pelo_codigo":true,"itens_sorteados":6,"itens_que_faltam":2,"faltam_por_motivo":[{"motivo":"condição de uso mais restrita que a do contrato","itens":1},{"motivo":"sem conteúdo disponível","itens":1}],
            """,
            TextOf(Content, "campanha.json"),
            StringComparison.Ordinal);

    [Theory]
    [InlineData(true, null)]
    [InlineData(false, "a campanha foi sorteada por um número que não sai")]
    public void DrawWithNothingMissingIsRedoneOnlyWhenItWasMadeByTheCodes(bool byCode, string? reason)
    {
        var campaign = ObjectOf(Whole with { Campaign = Whole.Campaign with { IsDrawnByCode = byCode } }, "campanha.json");
        var draw = Assert.Single(campaign["sorteios"]!.AsArray())!;

        Assert.Equal((byCode, reason), ((bool)draw["refaz_so_com_o_arquivo"]!, (string?)draw["motivo"]));
        Assert.Equal((byCode, 0), ((bool)campaign["pelo_codigo"]!, (int)campaign["itens_que_faltam"]!));
        Assert.Empty(campaign["faltam_por_motivo"]!.AsArray());
    }

    [Fact]
    public void ShareDrawnAgainIsNeverRedoneAndTheFirstDrawStillIs() =>
        Assert.Contains(
            """
            "sorteios":[{"tipo":"inicial","semente":"5eed00","refaz_so_com_o_arquivo":true,"motivo":null},{"tipo":"nova_divisao","semente":"5eed0b","refaz_so_com_o_arquivo":false,"motivo":"parte das leituras que restavam naquele momento, que o arquivo não traz"},{"tipo":"nova_divisao","semente":"5eed0a","refaz_so_com_o_arquivo":false,"motivo":"parte das leituras que restavam naquele momento, que o arquivo não traz"}]
            """,
            TextOf(Whole with { Campaign = Whole.Campaign with { LaterSeeds = ["5eed0b", "5eed0a"] } }, "campanha.json"),
            StringComparison.Ordinal);

    [Fact]
    public void RulesLeaveEachUnderItsName() =>
        Assert.Equal(
            """
            {"forma":"conversation","porcentagem_em_par":71,"porcentagem_da_segunda_passagem":12,"dias_ate_a_segunda_passagem":14,"porcentagem_minima":5,"conta_categorias":false,"conta_principal":false,"conta_dimensoes":false,"tolerancia_de_limite":3,"credito_parcial":"jaccard","distancia":"nominal","arbitragem":"zqx-arbitragem","com_sugestao":false,"parada":"all_decided"}
            """,
            ObjectOf(Content, "campanha.json")["regras"]!.ToJsonString());

    [Theory]
    [InlineData("conta_categorias")]
    [InlineData("conta_principal")]
    [InlineData("conta_dimensoes")]
    [InlineData("com_sugestao")]
    public void RuleThatIsOnIsTheOnlyOneSaidToBe(string name)
    {
        var rules = Content.Campaign.Rules with
        {
            CountsCategories = name == "conta_categorias",
            CountsPrincipal = name == "conta_principal",
            CountsAxes = name == "conta_dimensoes",
            HasSuggestion = name == "com_sugestao",
        };

        Assert.Equal([name], NamesOfTheTrue(ObjectOf(Content with { Campaign = Content.Campaign with { Rules = rules } }, "campanha.json")["regras"]!));
    }

    [Fact]
    public void DrawnItemsLeaveWithWhoHadReadThemAndPeopleWithWhetherTheyLeft()
    {
        var campaign = ObjectOf(Content, "campanha.json");

        Assert.Equal("""{"codigo":"ZQX9","ja_lido_por":["ZQA-222","ZQB-333"],"conteudo_repetido":true}""", campaign["itens"]!.AsArray()[^1]!.ToJsonString());
        Assert.Equal("""[{"codigo":"ZQA-222","saiu":false},{"codigo":"ZQB-333","saiu":true}]""", campaign["pessoas"]!.ToJsonString());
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
