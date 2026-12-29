using System.Text.Json.Nodes;
using Core.Export.Writing;
using static Core.Export.Tests.Writing.DatasetCase;

namespace Core.Export.Tests.Writing;

/// <summary>What the set declares of itself.</summary>
public sealed class DatasetManifestTests
{
    [Fact]
    public void ManifestSaysWhatTheDigestCovers()
    {
        var digest = Read(Content)["resumo"]!;

        Assert.Equal(DigestOf(Content), (string?)digest["valor"]);
        Assert.Equal(DatasetWriter.Of(Content).Select(file => file.Name).Order(StringComparer.Ordinal), Texts(digest["cobre"]!.AsArray()));
        Assert.Equal(["manifesto.json", "o arquivo ZIP"], Texts(digest["nao_cobre"]!.AsArray()));
        Assert.Equal("sha256sum -c RESUMOS", (string?)digest["como_conferir"]);
        Assert.Equal(("SHA-256", "RESUMOS"), ((string?)digest["algoritmo"], (string?)digest["calculado_sobre"]));
    }

    [Fact]
    public void TwoDeliveriesDifferOnlyInWhatTheManifestNames()
    {
        var one = Read(Content);
        var other = Read(Content, delivery: new DatasetDelivery("zqx-marca-2", 42, "bb22"));

        var different = one.Where(field => !JsonNode.DeepEquals(field.Value, other[field.Key])).Select(field => field.Key);

        Assert.Equal(Texts(one["varia_por_entrega"]!.AsArray()), different);
        Assert.Equal(["marca", "topo_da_cadeia"], different);
    }

    [Fact]
    public void ManifestAnswersWhetherOneContainsTheOther()
    {
        var part = Read(Content);
        var whole = Read(Whole, Cut with { Request = new ExportRequest("zqx_restrita", LeavesOut: false) });
        var another = Read(Whole with { Campaign = Whole.Campaign with { Seed = "5eed01" } }, Cut with { Request = new ExportRequest("zqx_restrita", LeavesOut: false) });

        Assert.True(Contains(whole, part));
        Assert.False(Contains(part, whole));
        Assert.False(Contains(another, part));
    }

    [Fact]
    public void ManifestTellsASetThatLeftNothingOutByTheConditionAndOneThatLostTheContentOfAnItem()
    {
        var whole = Read(Whole);
        var stricterContract = Read(Whole, Cut with { Request = new ExportRequest("zqx_restrita", LeavesOut: false) });
        var emptied = Read(Whole with
        {
            Selection = Whole.Selection with { LeftOut = [.. Whole.Selection.LeftOut, new(ExportItem.Emptied, 1)] },
            Campaign = Whole.Campaign with { Drawn = [.. Content.Campaign.Drawn.Where(item => item.Code != Stricter)] },
        });

        Assert.True(Contains(whole, stricterContract));
        Assert.True(Contains(whole, emptied));
        Assert.False(Contains(emptied, whole));
    }

    [Fact]
    public void ManifestDeclaresTheCutTheCountsAndTheVersions()
    {
        var manifest = Read(Content with { Selection = Content.Selection with { StaleSpans = 6 } });

        Assert.Equal("cdg-dataset/1", (string?)manifest["esquema"]);
        Assert.Equal(
            """{"dominio":"zqx-dominio","taxonomia":"ensaio-1","campanha":"5eed00","condicao_do_contrato":"zqx_media","deixa_de_fora_o_mais_restrito":true,"condicoes_da_mais_restrita":["zqx_restrita","zqx_media","zqx_aberta"]}""",
            manifest["recorte"]!.ToJsonString());
        Assert.Equal(6, (int)manifest["anotacoes_de_trecho_fora"]!);
        Assert.Equal("""{"sequencia":41,"resumo":"aa11"}""", manifest["topo_da_cadeia"]!.ToJsonString());
        Assert.Equal(
            """{"total":3,"conteudos_distintos":2,"por_forma":[{"forma":"conversation","itens":3}],"por_categoria":[{"categoria":"zqx-cat-a","itens":2},{"categoria":"zqx-cat-b","itens":2}],"soma_das_categorias_excede_o_total":true}""",
            manifest["itens"]!.ToJsonString());
        Assert.Equal("""{"nucleo":"9.9.9","sanitizacao":["7"],"sanitizacao_do_conjunto_sintetico":"7","itens_de_outra_sanitizacao":0,"modelo":["pt_core_news_md@3.8.0"],"itens_sem_modelo_declarado":1}""", manifest["versoes"]!.ToJsonString());
        Assert.Equal(
            """{"itens":{"minimo":3,"medido":3},"itens_por_categoria":{"minimo":1,"medido":2},"razao_entre_a_maior_e_a_menor":{"maximo":4,"medido":1}}""",
            manifest["suficiencia"]!.ToJsonString());
        Assert.Equal(("zqx_media", "PALAVRAS_DO_SELO"), ((string?)manifest["condicao_de_uso"], (string?)manifest["selo"]));
    }

    [Fact]
    public void ManifestCountsWhatOfTheReadingsStayedOut()
    {
        var none = Read(Content);
        var some = Read(Content with { StaleSupports = 7, WholeReadingsLeftOut = 8 });

        Assert.Equal((0, 0), ((int)none["apoios_fora"]!, (int)none["leituras_do_todo_fora"]!));
        Assert.Equal((7, 8), ((int)some["apoios_fora"]!, (int)some["leituras_do_todo_fora"]!));
        Assert.Equal((string?)none["comparacao"], (string?)some["comparacao"]);
    }

    [Fact]
    public void ManifestSaysTheDatesWereMovedByWholeDaysAndThePeriodTheyCover()
    {
        var manifest = Read(Content);

        Assert.Equal("""{"primeira_mensagem":"2019-05-05T08:00:00Z","ultima_mensagem":"2019-05-07T08:00:00Z"}""", manifest["periodo_coberto"]!.ToJsonString());
        Assert.Contains("dias inteiros", (string?)manifest["datas"], StringComparison.Ordinal);
    }

    [Fact]
    public void SetWithNoMessageCoversNoPeriod() =>
        Assert.Null(Read(Content with { Items = [.. Content.Items.Select(item => item with { SaidAt = null })] })["periodo_coberto"]);

    [Fact]
    public void ReasonsOfWhatStaysOutAreCountedInWordsThatSpeakOfNoRemoval()
    {
        var content = Content with { Selection = Content.Selection with { LeftOut = [.. Content.Selection.LeftOut, new("neither", 2), new("several", 3)] } };

        Assert.Equal(
            [
                ("condição de uso mais restrita que a do contrato", 1), ("não decidível: leituras com motivos diferentes", 3), ("não decidível: nenhuma das leituras serve", 2),
                ("não decidível: zqx-motivo", 1), ("sem conteúdo disponível", 1),
            ],
            Read(content)["fora"]!.AsArray().Select(reason => ((string)reason!["motivo"]!, (int)reason["itens"]!)));
    }

    [Fact]
    public void TwoCutsThatDifferByTheStricterMaterialTellHowManyItemsAndNeitherWhichNorWhereFrom()
    {
        var every = Content with
        {
            Selection = Content.Selection with
            {
                Items = [.. Content.Selection.Items, Stricter],
                LeftOut = [.. Content.Selection.LeftOut.Where(left => left.Name != ExportItem.Stricter)],
                Condition = "zqx_restrita",
            },
            Items = [.. Content.Items, Content.Items[0] with { Code = Stricter, Position = 3 }],
        };
        DatasetFile[] manifests = [ManifestOf(Content), ManifestOf(every, Cut with { Request = new ExportRequest("zqx_restrita", LeavesOut: false) })];

        var said = manifests.Select(manifest => JsonNode.Parse(TextOf(manifest))!).ToList();

        Assert.Equal([3, 4], said.Select(manifest => (int)manifest["itens"]!["total"]!));
        Assert.Equal(
            [1, 0], said.Select(manifest => manifest["fora"]!.AsArray().Where(left => (string?)left!["motivo"] == "condição de uso mais restrita que a do contrato").Sum(left => (int)left!["itens"]!)));
        Assert.All(manifests, manifest => Assert.All([Stricter, $"{FirstConversation}", "AUTOR_1", "TEXTO_"], told => Assert.DoesNotContain(told, TextOf(manifest), StringComparison.Ordinal)));
    }

    [Fact]
    public void ItemsOfAnotherSanitizationThanTheOneOfTheSyntheticSetAreCounted()
    {
        var older = Content with { Items = [Content.Items[0] with { SanitizationVersion = "6" }, .. Content.Items.Skip(1)] };

        Assert.Equal(1, (int)Read(older)["versoes"]!["itens_de_outra_sanitizacao"]!);
    }

    [Fact]
    public void ManifestDeclaresWhatWasHeldBack()
    {
        var nothing = Whole with
        {
            Selection = Whole.Selection with { Undecidable = [], LeftOut = [] },
            Campaign = Whole.Campaign with
            {
                Rules = Whole.Campaign.Rules with { PairPercent = 50 },
                Drawn = [.. Whole.Campaign.Drawn.Where(item => item.Code != Undecidable)],
            },
        };

        Assert.Null(Read(nothing)["comparacao"]);
        Assert.All([Whole, nothing with { Selection = nothing.Selection with { StaleSpans = 1 } }], content =>
        {
            var words = (string)Read(content)["comparacao"]!;
            Assert.StartsWith("Parte do material anotado não está neste conjunto", words, StringComparison.Ordinal);
            Assert.EndsWith("é de números e de procedimento.", words, StringComparison.Ordinal);
            Assert.DoesNotMatch("(?i)remo[vç]|exclu|apag|retir", words);
        });
    }

    // The rule the document of the format gives to who has only the two files.
    private static bool Contains(JsonObject one, JsonObject other)
    {
        var (cut, asked) = (one["recorte"]!, other["recorte"]!);
        var degrees = Texts(cut["condicoes_da_mais_restrita"]!.AsArray());
        return (string?)cut["campanha"] == (string?)asked["campanha"]
            && (OutBy(one, "condição de uso mais restrita que a do contrato") == 0
                || Array.IndexOf(degrees, (string?)cut["condicao_do_contrato"]) <= Array.IndexOf(degrees, (string?)asked["condicao_do_contrato"]))
            && OutBy(one, "sem conteúdo disponível") <= OutBy(other, "sem conteúdo disponível");
    }

    private static int OutBy(JsonObject manifest, string words) =>
        manifest["fora"]!.AsArray().Where(reason => (string?)reason!["motivo"] == words).Sum(reason => (int)reason!["itens"]!);

    private static JsonObject Read(DatasetContent content, DatasetCut? cut = null, DatasetDelivery? delivery = null) => JsonNode.Parse(TextOf(ManifestOf(content, cut, delivery)))!.AsObject();
}
