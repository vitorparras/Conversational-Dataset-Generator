using System.Text.Json.Nodes;

namespace Core.Export.Writing;

/// <summary>What the set says of itself to who has nothing else: the cut it came from, what the digest covers and what changes from one delivery to another.</summary>
public static class DatasetManifest
{
    /// <summary>The name of the file.</summary>
    public const string Name = "manifesto.json";

    private const string Dates =
        "Os instantes das mensagens foram deslocados por um mesmo número de dias inteiros, que não é declarado. Os intervalos e a hora do dia são os verdadeiros; a data e o dia da semana, não.";

    private const string Comparison =
        "Parte do material anotado não está neste conjunto: 'fora' e 'anotacoes_de_trecho_fora' dizem quanto. A comparação entre quem produziu e quem recebe é de números e de procedimento.";

    /// <summary>The manifest, which the digest of the set does not cover.</summary>
    /// <param name="content">What the files were written from.</param>
    /// <param name="files">The files the digest covers.</param>
    /// <param name="cut">What was asked.</param>
    /// <param name="delivery">What is of this delivery alone.</param>
    public static DatasetFile Of(DatasetContent content, IReadOnlyCollection<DatasetFile> files, DatasetCut cut, DatasetDelivery delivery)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(cut);
        ArgumentNullException.ThrowIfNull(delivery);
        var selection = content.Selection;
        return DatasetJson.File(Name, new JsonObject
        {
            ["esquema"] = ExportRule.Schema,
            ["recorte"] = new JsonObject
            {
                ["dominio"] = content.Domain,
                ["taxonomia"] = selection.Version,
                ["campanha"] = content.Campaign.Seed,
                ["condicao_do_contrato"] = cut.Request.Condition,
                ["deixa_de_fora_o_mais_restrito"] = cut.Request.LeavesOut,
                ["condicoes_da_mais_restrita"] = DatasetJson.List(cut.Conditions.Select(condition => (JsonNode?)condition)),
            },
            ["versoes"] = VersionsOf(content.Items, cut),
            ["itens"] = ItemsOf(content.Items, selection),
            ["periodo_coberto"] = PeriodOf(content),
            ["datas"] = Dates,
            ["suficiencia"] = SufficiencyOf(selection, cut.Floors),
            ["condicao_de_uso"] = selection.Condition,
            ["fora"] = DatasetReasons.ListOf(selection.LeftOut),
            ["anotacoes_de_trecho_fora"] = selection.StaleSpans,
            ["apoios_fora"] = content.StaleSupports,
            ["leituras_do_todo_fora"] = content.WholeReadingsLeftOut,
            ["comparacao"] = selection.LeftOut.Count > 0 || selection.StaleSpans > 0 ? Comparison : null,
            ["medidas_nao_publicadas"] = DatasetMeasuresFile.NotPublishedIn(files),
            ["resumo"] = new JsonObject
            {
                ["algoritmo"] = "SHA-256",
                ["valor"] = DatasetArchive.DigestOf(DatasetArchive.SumsOf(files)),
                ["calculado_sobre"] = DatasetArchive.SumsName,
                ["cobre"] = DatasetJson.Sorted(files.Select(file => file.Name)),
                ["nao_cobre"] = DatasetJson.List([Name, "o arquivo ZIP"]),
                ["como_conferir"] = "sha256sum -c " + DatasetArchive.SumsName,
            },
            ["varia_por_entrega"] = DatasetJson.List(["marca", "topo_da_cadeia"]),
            ["marca"] = delivery.Mark,
            ["topo_da_cadeia"] = new JsonObject { ["sequencia"] = delivery.ChainSequence, ["resumo"] = delivery.ChainDigest },
            ["selo"] = cut.SealWords,
        });
    }

    private static JsonObject VersionsOf(IReadOnlyList<DatasetItem> items, DatasetCut cut) => new()
    {
        ["nucleo"] = cut.CoreVersion,
        ["sanitizacao"] = DatasetJson.Sorted(items.Select(item => item.SanitizationVersion)),
        ["sanitizacao_do_conjunto_sintetico"] = cut.SanitizationVersion,
        ["itens_de_outra_sanitizacao"] = items.Count(item => item.SanitizationVersion != cut.SanitizationVersion),
        ["modelo"] = DatasetJson.Sorted(items.Select(item => item.ModelVersion).OfType<string>()),
        ["itens_sem_modelo_declarado"] = items.Count(item => item.ModelVersion is null),
    };

    private static JsonObject ItemsOf(IReadOnlyList<DatasetItem> items, ExportSelection selection) => new()
    {
        ["total"] = items.Count,
        ["conteudos_distintos"] = items.DistinctBy(item => item.RepeatedContent is { } shared ? (object)shared : item.Code).Count(),
        ["por_forma"] = DatasetJson.List(items.CountBy(item => item.Form, StringComparer.Ordinal).OrderBy(form => form.Key, StringComparer.Ordinal)
            .Select(form => new JsonObject { ["forma"] = form.Key, ["itens"] = form.Value })),
        ["por_categoria"] = DatasetJson.List(selection.Categories.Select(category => new JsonObject { ["categoria"] = category.Name, ["itens"] = category.Items })),
        ["soma_das_categorias_excede_o_total"] = selection.CategoriesExceedItems,
    };

    private static JsonObject? PeriodOf(DatasetContent content) => content.Items.Any(item => item.SaidAt is not null)
        ? new JsonObject
        {
            ["primeira_mensagem"] = DatasetJson.Moment(content.Items.Min(item => item.SaidAt), content.ShiftDays),
            ["ultima_mensagem"] = DatasetJson.Moment(content.Items.Max(item => item.SaidAt), content.ShiftDays),
        }
        : null;

    private static JsonObject SufficiencyOf(ExportSelection selection, ExportFloors floors) => new()
    {
        ["itens"] = new JsonObject { ["minimo"] = floors.Items, ["medido"] = selection.Items.Count },
        ["itens_por_categoria"] = new JsonObject { ["minimo"] = floors.PerCategory, ["medido"] = selection.Categories.Select(category => (int?)category.Items).Min() },
        ["razao_entre_a_maior_e_a_menor"] = new JsonObject { ["maximo"] = floors.Ratio, ["medido"] = selection.Ratio is { } ratio ? Math.Round(ratio, 6) : null },
    };
}
