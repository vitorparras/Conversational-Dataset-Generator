using System.Text.Json.Nodes;

namespace Core.Export.Writing;

/// <summary>What the campaign declared and drew. An item that is in no file is counted and never named, and each draw says whether the file alone is enough to redo it.</summary>
internal static class DatasetCampaignFile
{
    internal static DatasetFile Of(DatasetCampaign campaign, DatasetNames names)
    {
        var listed = campaign.Drawn.Where(item => names.Known(item.Code) is not null).OrderBy(item => item.Code, StringComparer.Ordinal).ToList();
        var missing = names.Missing.Sum(reason => reason.Items);
        if (listed.Count != names.Named || campaign.Drawn.Count - listed.Count != missing)
        {
            throw new ArgumentException("The items drawn are not the ones the selection tells of.", nameof(campaign));
        }

        return DatasetJson.File("campanha.json", new JsonObject
        {
            ["regras"] = RulesOf(campaign.Rules),
            ["sorteios"] = DatasetJson.List(campaign.LaterSeeds.Select(seed => DrawOf("nova_divisao", seed, "parte das leituras que restavam naquele momento, que o arquivo não traz"))
                .Prepend(DrawOf("inicial", campaign.Seed, WhyTheFirstIsNotRedone(campaign, missing)))),
            ["pelo_codigo"] = campaign.IsDrawnByCode,
            ["itens_sorteados"] = campaign.Drawn.Count,
            ["itens_que_faltam"] = missing,
            ["faltam_por_motivo"] = DatasetReasons.ListOf(names.Missing),
            ["pessoas"] = DatasetJson.List(campaign.People.OrderBy(person => person.Code, StringComparer.Ordinal)
                .Select(person => new JsonObject { ["codigo"] = person.Code, ["saiu"] = person.HasLeft })),
            ["itens"] = DatasetJson.List(listed.Select(item => new JsonObject
            {
                ["codigo"] = item.Code,
                ["ja_lido_por"] = DatasetJson.Sorted(item.ReadBefore),
                ["conteudo_repetido"] = item.IsRepeated,
            })),
        });
    }

    private static JsonObject DrawOf(string kind, string seed, string? reason) =>
        new() { ["tipo"] = kind, ["semente"] = seed, ["refaz_so_com_o_arquivo"] = reason is null, ["motivo"] = reason };

    private static string? WhyTheFirstIsNotRedone(DatasetCampaign campaign, int missing) => (campaign.IsDrawnByCode, missing) switch
    {
        (false, _) => "a campanha foi sorteada por um número que não sai",
        (_, > 0) => "falta item sorteado",
        _ => null,
    };

    private static JsonObject RulesOf(DatasetRules rules) => new()
    {
        ["forma"] = rules.Form,
        ["porcentagem_em_par"] = rules.PairPercent,
        ["porcentagem_da_segunda_passagem"] = rules.RepeatPercent,
        ["dias_ate_a_segunda_passagem"] = rules.RepeatDays,
        ["porcentagem_minima"] = rules.FloorPercent,
        ["conta_categorias"] = rules.CountsCategories,
        ["conta_principal"] = rules.CountsPrincipal,
        ["conta_dimensoes"] = rules.CountsAxes,
        ["tolerancia_de_limite"] = rules.BoundaryTolerance,
        ["credito_parcial"] = rules.Credit,
        ["distancia"] = rules.Distance,
        ["arbitragem"] = rules.Arbitration,
        ["com_sugestao"] = rules.HasSuggestion,
        ["parada"] = rules.Stop,
    };
}
