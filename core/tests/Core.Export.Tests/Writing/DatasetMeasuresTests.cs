using System.Text.Json.Nodes;
using Core.Export.Writing;
using static Core.Export.Tests.Writing.DatasetCase;
using static Core.Export.Tests.Writing.MeasuredCase;

namespace Core.Export.Tests.Writing;

/// <summary>The measures the set publishes, each redone from the other files by an arithmetic of its own.</summary>
public sealed class DatasetMeasuresTests
{
    [Theory]
    [InlineData("uma_vez", false)]
    [InlineData("todas", true)]
    public void MeasureIsRedoneFromTheFileAlone(string counting, bool everyOccurrence) =>
        Assert.Equal(new MeasuresRedone(MeasuredCase.Content).BetweenPeople(everyOccurrence), ValuesOf(MeasuredCase.Content, counting));

    [Fact]
    public void AgreementOfAPersonWithThemselvesIsRedoneFromTheFileAlone()
    {
        var published = ValuesOf(MeasuredCase.Content, "sem_repetidas").Where(measure => measure.Key.StartsWith("consigo", StringComparison.Ordinal));

        Assert.Equal(new MeasuresRedone(MeasuredCase.Content).WithThemselves(), published);
    }

    [Fact]
    public void EveryMeasureSaysHowItCounted()
    {
        var measures = MeasuresOf(MeasuredCase.Content);
        string[] ways = ["uma_vez", "todas", "sem_repetidas"];

        Assert.All(measures, measure =>
        {
            Assert.Contains((string)measure["contagem"]!, ways);
            Assert.Equal(("zqx-dominio", "ensaio-1", "item"), ((string?)measure["dominio"], (string?)measure["taxonomia"], (string?)measure["unidade"]));
            Assert.Equal((int)measure["itens"]!, measure["pessoas_por_item"]!.AsArray().Sum(people => (int)people!["itens"]!));
        });
        Assert.All(measures.Where(measure => (string?)measure["denominador_de"] == "itens" && (string?)measure["nome"] != "itens_medidos"), measure => Assert.Equal((int)measure["denominador"]!, (int)measure["itens"]!));
        Assert.Equal(measures.Count(measure => (string?)measure["nome"] == "concordancia_total"), measures.Where(measure => (string?)measure["nome"] == "concordancia_total").Select(measure => (string?)measure["contagem"]).Distinct().Count());
    }

    [Fact]
    public void MeasureLeavesWithEverythingTheFormatNamesAndNothingElse()
    {
        Assert.Equal(
            """{"nome":"concordancia_principal","de":[],"contagem":"uma_vez","dominio":"zqx-dominio","taxonomia":"ensaio-1","unidade":"item","funcao":"igualdade","valor":0.5,"numerador":2,"denominador":4,"denominador_de":"itens","itens":4,"pessoas_por_item":[{"pessoas":2,"itens":3},{"pessoas":3,"itens":1}],"fora":{"principal_escolhido_contra_empate":1},"detalhe":{"itens_com_empate":0}}""",
            Measure(MeasuredCase.Content, "concordancia_principal", "uma_vez").ToJsonString());
        Assert.Equal(
            """{"nome":"kappa_por_par","de":["ZQA-222","ZQB-333"],"contagem":"todas","dominio":"zqx-dominio","taxonomia":"ensaio-1","unidade":"item","funcao":"igualdade","valor":0,"numerador":null,"denominador":4,"denominador_de":"itens","itens":4,"pessoas_por_item":[{"pessoas":2,"itens":3},{"pessoas":3,"itens":1}],"fora":{"principal_escolhido_contra_empate":1},"detalhe":{"concordancia_observada":0.5,"concordancia_ao_acaso":0.5,"peso_da_categoria_mais_usada":0.5}}""",
            Measure(MeasuredCase.Content, "kappa_por_par", "todas").ToJsonString());
        Assert.Equal(
            """{"nome":"alfa_uniforme","de":[],"contagem":"uma_vez","dominio":"zqx-dominio","taxonomia":"ensaio-1","unidade":"item","funcao":"igualdade","valor":-0.162791,"numerador":null,"denominador":11,"denominador_de":"leituras","itens":5,"pessoas_por_item":[{"pessoas":2,"itens":4},{"pessoas":3,"itens":1}],"fora":{},"detalhe":{"discordancia_observada":0.909091,"discordancia_ao_acaso":0.781818}}""",
            Measure(MeasuredCase.Content, "alfa_uniforme", "uma_vez").ToJsonString());
    }

    [Fact]
    public void CategoryAndPersonSayTheReadingsTheyWereTakenOver()
    {
        var category = Measure(MeasuredCase.Content, "concordancia_por_categoria", "uma_vez", "zqx-c");
        var person = Measure(MeasuredCase.Content, "concordancia_por_pessoa_e_categoria", "todas", C, "zqx-b");

        Assert.Equal(("leituras com a categoria", 1, 1, 0m), ((string?)category["denominador_de"], (int)category["denominador"]!, (int)category["itens"]!, (decimal)category["numerador"]!));
        Assert.Equal((2, 2, 1m), ((int)person["denominador"]!, (int)person["itens"]!, (decimal)person["numerador"]!));
        Assert.Null(Measure(MeasuredCase.Content, "concordancia_por_categoria", "uma_vez", "zqx-d")["valor"]);
    }

    [Fact]
    public void SingleReadingIsReportedApart()
    {
        var entered = Measure(MeasuredCase.Content, "itens_medidos", "uma_vez");

        Assert.Equal("""{"uma_leitura_so":1,"sem_decisao":1,"outra_ocorrencia_conta":1,"leituras_da_conversa_inteira":1}""", entered["fora"]!.ToJsonString());
        Assert.Equal((5, 8), ((int)entered["numerador"]!, (int)entered["denominador"]!));
        Assert.Equal("""[{"pessoas":1,"itens":1},{"pessoas":2,"itens":6},{"pessoas":3,"itens":1}]""", entered["pessoas_por_item"]!.ToJsonString());
    }

    [Fact]
    public void DimensionSaysTheItemsWithoutAValue() =>
        Assert.Equal((2, 3), ((int)Measure(MeasuredCase.Content, "concordancia_por_dimensao", "uma_vez", "zqx-e")["denominador"]!, (int)Measure(MeasuredCase.Content, "concordancia_por_dimensao", "uma_vez", "zqx-e")["fora"]!["sem_valor"]!));

    [Fact]
    public void UndecidableStillDisagrees()
    {
        var without = MeasuredCase.Of([.. MeasuredCase.Content.Readings.Where(reading => reading.Item != MeasuredCase.Undecidable)], new() { ["ZQM1"] = 1, ["ZQM3"] = 1 }, []);

        var (with, one) = (Measure(MeasuredCase.Content, "concordancia_total", "todas"), Measure(without, "concordancia_total", "todas"));

        Assert.Equal((int)one["denominador"]! + 1, (int)with["denominador"]!);
        Assert.Equal((decimal)one["numerador"]!, (decimal)with["numerador"]!);
    }

    [Fact]
    public void ResolutionNeverEntersTheAgreement()
    {
        var resolved = MeasuredCase.Content with { Resolutions = [new("ZQM3", A, "zqx-motivo", null), new(MeasuredCase.Undecidable, null, "taxonomy_reason", "zqx-motivo")] };

        Assert.NotEqual(TextOf(MeasuredCase.Content, "arbitragens.jsonl"), TextOf(resolved, "arbitragens.jsonl"));
        Assert.Equal(TextOf(MeasuredCase.Content, "medidas.json"), TextOf(resolved, "medidas.json"));
        Assert.Contains("antes da arbitragem", (string?)ObjectOf(resolved, "medidas.json")["como"], StringComparison.Ordinal);
    }

    [Fact]
    public void TotalAndDistinctAreBothSaid()
    {
        var items = JsonNode.Parse(TextOf(ManifestOf(MeasuredCase.Content)))!["itens"]!;

        Assert.Equal((7, 6), ((int)items["total"]!, (int)items["conteudos_distintos"]!));
        Assert.Equal((5, 6), ((int)Measure(MeasuredCase.Content, "itens_medidos", "uma_vez")["numerador"]!, (int)Measure(MeasuredCase.Content, "itens_medidos", "todas")["numerador"]!));
    }

    [Fact]
    public void ReplicatedStaysOutOfTheSecondPass()
    {
        var own = Measure(MeasuredCase.Content, "consigo_total", "sem_repetidas", A);

        Assert.Equal((2, 1), ((int)own["denominador"]!, (int)own["numerador"]!));
        Assert.Equal("""{"conteudo_repetido":1,"sem_a_primeira_leitura":0,"sem_decisao":0,"principal_escolhido_contra_empate":0}""", own["fora"]!.ToJsonString());
    }

    [Fact]
    public void SecondPassWithNothingToCompareIsSaidAndHasNoValue()
    {
        var content = MeasuredCase.Of([Reading("ZQM1", A, "zqx-a"), Reading("ZQM2", B, "zqx-a"), Again("ZQM1", A, "zqx-a"), Again("ZQM2", A, "zqx-a")], new() { ["ZQM1"] = 1 }, []) with { Resolutions = [] };

        var own = Measure(content, "consigo_total", "sem_repetidas", A);

        Assert.Null(own["valor"]);
        Assert.Equal("""{"conteudo_repetido":1,"sem_a_primeira_leitura":1,"sem_decisao":0,"principal_escolhido_contra_empate":0}""", own["fora"]!.ToJsonString());
    }

    [Fact]
    public void SecondPassOfAFirstReadingThatWasNotIndependentIsNotCompared()
    {
        DatasetReading[] readings =
        [
            Reading("ZQM1", A, "zqx-a"), Reading("ZQM2", B, "zqx-a"), Reading("ZQM2", A, "zqx-b") with { IsIndependent = false },
            Again("ZQM1", A, "zqx-a"), Again("ZQM2", A, "zqx-a"),
        ];
        var content = MeasuredCase.Of(readings, [], []) with { Resolutions = [] };

        var own = Measure(content, "consigo_total", "sem_repetidas", A);

        Assert.Equal((1m, 1), ((decimal)own["valor"]!, (int)own["denominador"]!));
        Assert.Equal("""{"conteudo_repetido":0,"sem_a_primeira_leitura":1,"sem_decisao":0,"principal_escolhido_contra_empate":0}""", own["fora"]!.ToJsonString());
    }

    [Fact]
    public void PersonWhoOnlyReadARepeatedItemAgainIsStillSaid()
    {
        var content = MeasuredCase.Of([Reading("ZQM1", A, "zqx-a"), Reading("ZQM2", B, "zqx-a"), Again("ZQM1", A, "zqx-a")], new() { ["ZQM1"] = 1 }, []) with { Resolutions = [] };

        var own = Measure(content, "consigo_total", "sem_repetidas", A);

        Assert.Null(own["valor"]);
        Assert.Equal("""{"conteudo_repetido":1,"sem_a_primeira_leitura":0,"sem_decisao":0,"principal_escolhido_contra_empate":0}""", own["fora"]!.ToJsonString());
    }

    [Fact]
    public void SecondPassTiedOrNotDecidedIsCountedApart()
    {
        var undecided = new DatasetReading { Item = "ZQM2", Person = A, IsPrincipalDerived = false, IsSecondPass = true, IsIndependent = false, UndecidedReason = "zqx-motivo" };
        DatasetReading[] readings =
        [
            Reading("ZQM1", A, "zqx-a"), Reading("ZQM2", A, "zqx-a"), Reading("ZQM3", A, "zqx-b"),
            Again("ZQM1", A, "zqx-a zqx-b") with { IsPrincipalDerived = true }, undecided, Again("ZQM3", A, "zqx-c"),
        ];
        var content = MeasuredCase.Of(readings, [], []) with { Resolutions = [] };

        var own = Measure(content, "consigo_principal", "sem_repetidas", A);

        Assert.Equal((0m, 1), ((decimal)own["valor"]!, (int)own["denominador"]!));
        Assert.Equal("""{"conteudo_repetido":0,"sem_a_primeira_leitura":0,"sem_decisao":1,"principal_escolhido_contra_empate":1}""", own["fora"]!.ToJsonString());
        Assert.Equal(new MeasuresRedone(content).WithThemselves(), ValuesOf(content, "sem_repetidas").Where(measure => measure.Key.StartsWith("consigo", StringComparison.Ordinal)));
    }

    [Fact]
    public void ItemTiedByBothIsCounted()
    {
        DatasetReading[] readings =
        [
            Reading("ZQM1", A, "zqx-a zqx-b") with { IsPrincipalDerived = true }, Reading("ZQM1", B, "zqx-a zqx-b") with { IsPrincipalDerived = true },
            Reading("ZQM2", A, "zqx-a"), Reading("ZQM2", B, "zqx-b"),
        ];
        var content = MeasuredCase.Of(readings, [], []) with { Resolutions = [] };

        var principal = Measure(content, "concordancia_principal", "uma_vez");

        Assert.Equal((1, 2, 0.5m), ((int)principal["detalhe"]!["itens_com_empate"]!, (int)principal["denominador"]!, (decimal)principal["valor"]!));
        Assert.Equal(0, (int)principal["fora"]!["principal_escolhido_contra_empate"]!);
    }

    [Fact]
    public void ItemThatRepeatsPointsToItsReference() =>
        Assert.Equal([null, null, "ZQM1", null, null, null, null], Texts(LinesOf(MeasuredCase.Content, "itens.jsonl").Select(line => line["repete"])));

    private static JsonObject[] MeasuresOf(DatasetContent content) => [.. ObjectOf(content, "medidas.json")["medidas"]!.AsArray().Select(measure => measure!.AsObject())];

    private static JsonObject Measure(DatasetContent content, string name, string counting, params string[] of) =>
        MeasuresOf(content).First(measure => (string?)measure["nome"] == name && (string?)measure["contagem"] == counting && (of.Length == 0 || Texts(measure["de"]!.AsArray()).SequenceEqual(of)));

    private static SortedDictionary<string, decimal?> ValuesOf(DatasetContent content, string counting) => new(
        MeasuresOf(content).Where(measure => (string?)measure["contagem"] == counting).ToDictionary(measure => string.Join(' ', [(string)measure["nome"]!, .. Texts(measure["de"]!.AsArray())]), measure => (decimal?)measure["valor"]),
        StringComparer.Ordinal);
}
