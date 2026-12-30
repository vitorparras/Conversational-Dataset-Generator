using System.Text.Json.Nodes;
using Core.Agreement;

namespace Core.Export.Writing;

/// <summary>The measures taken from the other files alone, and the name of each one they do not sustain.</summary>
internal static class DatasetMeasuresFile
{
    private const string Name = "medidas.json";
    private const string NotPublished = "nao_publicadas";
    private const string Once = "uma_vez";
    private const string Every = "todas";
    private const string WithoutRepeated = "sem_repetidas";

    private const string How =
        "Calculadas só com as leituras deste conjunto, antes da arbitragem, que não entra em nenhuma. Podem diferir das que a ferramenta mostrou: item que está fora do conjunto não entra, e entre os de mesmo conteúdo conta o de menor código.";

    internal static DatasetFile Of(string domain, IReadOnlyCollection<DatasetFile> files)
    {
        var read = new DatasetReadBack(files);
        var once = Told(DatasetAgreement.BetweenPeople(read.BetweenPeople, Conventions(ReplicatedCounting.Once)), Once);
        var certain = Told(DatasetAgreement.BetweenPeople(read.WithoutTheUncertain(), Conventions(ReplicatedCounting.Once)), Once).Select(DatasetJson.Of).ToHashSet(StringComparer.Ordinal);
        var (sustained, uncertain) = (once.Where(measure => certain.Contains(DatasetJson.Of(measure))), once.Where(measure => !certain.Contains(DatasetJson.Of(measure))));
        var redone = read.HasSecondPass && read.WhyTheDrawIsNotRedone is null ? DatasetAgreement.NotReadAgain(read) : [];
        return DatasetJson.File(Name, new JsonObject
        {
            ["como"] = How,
            ["medidas"] = InOrder(sustained
                .Concat(Told(DatasetAgreement.BetweenPeople(read.BetweenPeople, Conventions(ReplicatedCounting.Every)), Every))
                .Concat(Told(DatasetAgreement.WithThemselves(read).Concat(redone), WithoutRepeated))),
            [NotPublished] = InOrder(uncertain
                .Select(measure => Unsustained((string)measure["nome"]!, Once, "há item não decidível com o conteúdo de outro, e o conjunto não diz de qual", measure["de"]!.DeepClone()))
                .Concat(WhatNoSetSustains(read))),
        });

        CampaignConventions Conventions(ReplicatedCounting counting) => new(counting, read.Axes, read.HasSuggestion) { Categories = read.Categories };

        List<JsonObject> Told(IEnumerable<DatasetMeasure> measures, string counting) => [.. measures.Select(measure => measure.Told(counting, domain, read.Version))];
    }

    /// <summary>The measures the file names as not published.</summary>
    internal static JsonNode NotPublishedIn(IEnumerable<DatasetFile> files) => JsonNode.Parse(files.Single(file => file.Name == Name).Content.Span)![NotPublished]!.DeepClone();

    private static IEnumerable<JsonObject> WhatNoSetSustains(DatasetReadBack read)
    {
        yield return Unsustained("concordancia_da_fronteira_do_trecho", null, "o conjunto traz os trechos de apoio de cada leitura, e não o trecho anotado");
        if (read.HasSuggestion)
        {
            const string Unknown = "o conjunto diz se o rótulo veio de uma sugestão, e não se ela foi aceita ou corrigida";
            yield return Unsustained("concordancia_sem_as_sugestoes_aceitas", null, Unknown);
            yield return Unsustained("destino_das_sugestoes", null, Unknown);
        }

        if (read.HasSecondPass && read.WhyTheDrawIsNotRedone is { } reason)
        {
            yield return Unsustained("segunda_leitura_que_faltou", WithoutRepeated, "o sorteio inicial, que diz quais itens deviam voltar, não se refaz: " + reason);
        }
    }

    private static JsonObject Unsustained(string name, string? counting, string reason, JsonNode? of = null) =>
        new() { ["nome"] = name, ["de"] = of ?? new JsonArray(), ["contagem"] = counting, ["motivo"] = reason };

    private static JsonArray InOrder(IEnumerable<JsonObject> measures) => DatasetJson.List(measures
        .OrderBy(measure => (string)measure["nome"]!, StringComparer.Ordinal).ThenBy(measure => (string?)measure["contagem"], StringComparer.Ordinal)
        .ThenBy(measure => DatasetJson.Of(measure["de"]!), StringComparer.Ordinal));
}
