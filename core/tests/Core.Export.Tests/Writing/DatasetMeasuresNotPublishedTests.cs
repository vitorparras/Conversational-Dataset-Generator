using System.Text.Json.Nodes;
using Core.Export.Writing;
using static Core.Export.Tests.Writing.DatasetCase;
using static Core.Export.Tests.Writing.MeasuredCase;

namespace Core.Export.Tests.Writing;

/// <summary>What the set does not sustain is named, with the reason, and nothing else is held back with it.</summary>
public sealed class DatasetMeasuresNotPublishedTests
{
    private const string UnknownRepetition = "há item não decidível com o conteúdo de outro, e o conjunto não diz de qual";

    [Theory]
    [InlineData(true, false, 40, "concordancia_da_fronteira_do_trecho")]
    [InlineData(false, false, 0, "concordancia_da_fronteira_do_trecho")]
    [InlineData(false, false, 40, "concordancia_da_fronteira_do_trecho segunda_leitura_que_faltou")]
    [InlineData(true, true, 40, "concordancia_da_fronteira_do_trecho concordancia_sem_as_sugestoes_aceitas destino_das_sugestoes")]
    public void WhatCannotBeRedoneIsNamed(bool byCode, bool suggested, int returning, string expected)
    {
        var campaign = MeasuredCase.Content.Campaign;
        var content = MeasuredCase.Content with { Campaign = campaign with { IsDrawnByCode = byCode, Rules = campaign.Rules with { HasSuggestion = suggested, RepeatPercent = returning } } };

        var named = NotPublished(content);

        Assert.Equal(expected.Split(' '), Texts(named.Select(measure => measure["nome"])));
        Assert.All(named, measure => Assert.False(string.IsNullOrWhiteSpace((string?)measure["motivo"])));
        Assert.Empty(named.Select(measure => (string)measure["nome"]!).Intersect(Published(content).Select(measure => (string)measure["nome"]!)));
        Assert.Equal(byCode && returning > 0, Published(content).Any(measure => (string?)measure["nome"] == "segunda_leitura_que_faltou"));
    }

    [Fact]
    public void ManifestNamesTheSameOnesWithTheReason()
    {
        var content = MeasuredCase.Content with { Campaign = MeasuredCase.Content.Campaign with { IsDrawnByCode = false } };

        var manifest = JsonNode.Parse(TextOf(ManifestOf(content)))!.AsObject();

        Assert.True(JsonNode.DeepEquals(ObjectOf(content, "medidas.json")["nao_publicadas"], manifest["medidas_nao_publicadas"]));
        Assert.Equal(
            ("segunda_leitura_que_faltou", "sem_repetidas", "o sorteio inicial, que diz quais itens deviam voltar, não se refaz: a campanha foi sorteada por um número que não sai"),
            ((string?)NotPublished(content)[^1]["nome"], (string?)NotPublished(content)[^1]["contagem"], (string?)NotPublished(content)[^1]["motivo"]));
    }

    /// <summary>Two pairs of items repeat each other, each read by two people of their own, and the undecidable one, read by the two that are left, repeats one of them or neither.</summary>
    [Theory]
    [InlineData("ZQM1", "ZQA-222 ZQB-333|ZQA-222 ZQC-444")]
    [InlineData("ZQM5", "ZQA-222 ZQC-444|ZQB-333 ZQC-444")]
    [InlineData("ZQM9", "ZQB-333 ZQC-444")]
    public void OnlyWhatDependsOnTheItemAnUndecidableOneRepeatsStaysOut(string undecidable, string pairs)
    {
        var content = WithUndecidable(undecidable);

        var named = NotPublished(content).Where(measure => (string?)measure["contagem"] == "uma_vez").ToArray();

        Assert.Equal(pairs.Split('|'), named.Where(measure => (string?)measure["nome"] == "kappa_por_par").Select(OfWhat));
        Assert.All(named, measure => Assert.Equal(UnknownRepetition, (string?)measure["motivo"]));
        Assert.Contains("itens_medidos", Texts(named.Select(measure => measure["nome"])));
        Assert.Contains(Published(content), measure => (string?)measure["contagem"] == "uma_vez" && (string?)measure["nome"] == "concordancia_por_categoria" && OfWhat(measure) == "zqx-d");
        Assert.Equal(new MeasuresRedone(content).BetweenPeople(everyOccurrence: true).Keys, NamesOf(Published(content), "todas"));
        Assert.Equal(new MeasuresRedone(content).BetweenPeople(everyOccurrence: false).Keys, NamesOf([.. Published(content), .. NotPublished(content)], "uma_vez"));
    }

    [Theory]
    [InlineData("ZQM1")]
    [InlineData("ZQM5")]
    [InlineData("ZQM9")]
    public void WhatIsPublishedOnceIsTheSameWhicheverItemTheUndecidableOneRepeats(string undecidable)
    {
        var content = WithUndecidable(undecidable);
        var published = Published(content).Where(measure => (string?)measure["contagem"] == "uma_vez").ToDictionary(NameOf, measure => (decimal?)measure["valor"]);
        SortedDictionary<string, decimal?>[] possible =
        [
            .. new Dictionary<string, string>[] { [], new() { [undecidable] = "ZQM2" }, new() { [undecidable] = "ZQM7" } }
                .Select(repeats => new MeasuresRedone(content, repeats).BetweenPeople(everyOccurrence: false))
        ];

        Assert.NotEmpty(published);
        Assert.All(possible, measures => Assert.All(published, measure => Assert.Equal(measures[measure.Key], measure.Value)));
        Assert.InRange(possible.Select(measures => $"{measures["itens_medidos"]} {measures["concordancia_total"]}").Distinct().Count(), 2, possible.Length);
    }

    [Fact]
    public void ItemWhoseContentNoOtherComparedOneHasTakesNothingOut()
    {
        var content = MeasuredCase.Of([Reading("ZQM1", A, "zqx-a"), Reading("ZQM1", B, "zqx-a"), Reading("ZQM5", A, "zqx-a"), Reading("ZQM5", B, "zqx-b"), Reading("ZQM7", A, "zqx-a")], new() { ["ZQM5"] = 1, ["ZQM7"] = 1 }, ["ZQM5"]);

        Assert.DoesNotContain("uma_vez", Texts(NotPublished(content).Select(measure => measure["contagem"])));
    }

    [Fact]
    public void NeitherTheMeasuresNorTheManifestSayWhichItemItIs()
    {
        var content = WithUndecidable("ZQM5");

        Assert.DoesNotContain("ZQM", TextOf(content, "medidas.json") + TextOf(ManifestOf(content)), StringComparison.Ordinal);
    }

    private static DatasetContent WithUndecidable(string code) => MeasuredCase.Of(
        [
            Reading("ZQM2", A, "zqx-a"), Reading("ZQM2", B, "zqx-a"), Reading("ZQM3", A, "zqx-a"), Reading("ZQM3", B, "zqx-b"),
            Reading("ZQM4", A, "zqx-d"), Reading("ZQM4", B, "zqx-d"), Reading("ZQM4", C, "zqx-d") with { IsIndependent = false },
            Reading("ZQM7", A, "zqx-c"), Reading("ZQM7", C, "zqx-c"), Reading("ZQM8", A, "zqx-c"), Reading("ZQM8", C, "zqx-b"),
            Reading(code, B, "zqx-a"), Reading(code, C, "zqx-b"),
        ],
        new() { ["ZQM2"] = 1, ["ZQM3"] = 1, ["ZQM7"] = 2, ["ZQM8"] = 2, [code] = 1 },
        [code]);

    private static JsonObject[] Published(DatasetContent content) => Listed(content, "medidas");

    private static JsonObject[] NotPublished(DatasetContent content) => Listed(content, "nao_publicadas");

    private static JsonObject[] Listed(DatasetContent content, string list) => [.. ObjectOf(content, "medidas.json")[list]!.AsArray().Select(measure => measure!.AsObject())];

    private static string OfWhat(JsonObject measure) => string.Join(' ', Texts(measure["de"]!.AsArray()));

    private static string NameOf(JsonObject measure) => string.Join(' ', [(string)measure["nome"]!, .. Texts(measure["de"]!.AsArray())]);

    private static IEnumerable<string> NamesOf(IEnumerable<JsonObject> measures, string counting) =>
        measures.Where(measure => (string?)measure["contagem"] == counting).Select(NameOf).Order(StringComparer.Ordinal);
}
