using System.Text.Json.Nodes;

namespace Core.Export.Writing;

/// <summary>
/// Writes the files of the set, the same bytes for the same records in whatever order they come. Only what the selection lets out is written: a reading of an item that is in no file is left
/// out, and the code of one is never said.
/// </summary>
public static class DatasetWriter
{
    /// <summary>The name of the file of the items, the one with their texts.</summary>
    public const string ItemsName = "itens.jsonl";

    /// <summary>The files the digest covers.</summary>
    public static IReadOnlyList<DatasetFile> Of(DatasetContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var names = new DatasetNames(content);
        if (content.Readings.Any(reading => reading.Item is null && names.ConversationOf(reading.Conversation) is null))
        {
            throw new ArgumentException("A reading of a whole material is of one of which nothing leaves.", nameof(content));
        }

        DatasetFile[] files =
        [
            DatasetJson.Lines(ItemsName, content.Items
                .OrderBy(item => names.ConversationOf(item.Conversation) ?? item.Code, StringComparer.Ordinal).ThenBy(item => item.Position).ThenBy(item => item.Code, StringComparer.Ordinal)
                .Select(item => DatasetJson.Of(ItemOf(item, names, content.ShiftDays)))),
            DatasetJson.Lines("anotacoes.jsonl", ReadingsOf(
                content.Readings.Where(reading => reading.Item is null || names.IsLeaving(reading.Item)), names)),
            DatasetJson.Lines("arbitragens.jsonl", content.Resolutions.Where(resolution => names.Known(resolution.Item) is not null)
                .Select(resolution => (resolution.Item, Line: DatasetJson.Of(ResolutionOf(resolution))))
                .OrderBy(one => one.Item, StringComparer.Ordinal).ThenBy(one => one.Line, StringComparer.Ordinal).Select(one => one.Line)),
            DatasetJson.Lines("fora.jsonl", ReadingsOf(content.Readings.Where(reading => names.IsUndecidable(reading.Item)), names)),
            DatasetCampaignFile.Of(content.Campaign, names),
            DatasetTaxonomyFile.Of(content.Taxonomy)
        ];
        return [.. files, DatasetMeasuresFile.Of(content.Domain, files), DatasetSheet.Of(content, files), DatasetSanitizationFile.Of()];
    }

    private static JsonObject ItemOf(DatasetItem item, DatasetNames names, int days) => new()
    {
        ["codigo"] = item.Code,
        ["conversa"] = names.ConversationOf(item.Conversation),
        ["posicao"] = item.Position,
        ["responde_a"] = item.RepliesTo,
        ["instante"] = DatasetJson.Moment(item.SaidAt, days),
        ["autor"] = item.AuthorMarker,
        ["forma"] = item.Form,
        ["texto"] = item.Text,
        ["repete"] = names.RepeatedBy(item),
    };

    // Two readings with the same item, person and pass are told apart by what they say, so that the order never depends on the one they came in.
    private static IEnumerable<string> ReadingsOf(IEnumerable<DatasetReading> readings, DatasetNames names) =>
        readings.Select(reading => (Reading: reading, Target: reading.Item ?? names.ConversationOf(reading.Conversation), Line: DatasetJson.Of(ReadingOf(reading, names))))
            .OrderBy(one => one.Target, StringComparer.Ordinal).ThenBy(one => one.Reading.Item is null).ThenBy(one => one.Reading.Person, StringComparer.Ordinal)
            .ThenBy(one => one.Reading.IsSecondPass).ThenBy(one => one.Line, StringComparer.Ordinal).Select(one => one.Line);

    private static JsonObject ReadingOf(DatasetReading reading, DatasetNames names) => new()
    {
        ["alvo"] = reading.Item is null ? "conversa" : "item",
        ["codigo"] = reading.Item ?? names.ConversationOf(reading.Conversation),
        ["pessoa"] = reading.Person,
        ["segunda_passagem"] = reading.IsSecondPass,
        ["independente"] = reading.IsIndependent,
        ["com_sugestao"] = reading.HadSuggestion,
        ["categorias"] = DatasetJson.Sorted(reading.Categories),
        ["principal"] = reading.Principal,
        ["principal_por_empate"] = reading.IsPrincipalDerived,
        ["dimensoes"] = DatasetJson.List(reading.AxisValues.Order(StringComparer.Ordinal).Select(value => value.Split('/', 2))
            .Select(parts => new JsonObject { ["eixo"] = parts[0], ["valor"] = parts[^1] })),
        ["motivo_de_nao_decidir"] = reading.UndecidedReason,
        ["apoio"] = DatasetJson.List(reading.Support.Where(support => names.Known(support.Item) is not null)
            .OrderBy(support => support.Item, StringComparer.Ordinal).ThenBy(support => support.Start).ThenBy(support => support.End)
            .Select(support => new JsonObject { ["codigo"] = support.Item, ["inicio"] = support.Start, ["fim"] = support.End })),
        ["apoio_no_todo"] = reading.IsSupportedByTheWhole,
        ["escopo"] = reading.Scope is { } scope
            ? new JsonObject { ["primeiro"] = names.Known(scope.First), ["ultimo"] = names.Known(scope.Last), ["vizinho_lido"] = scope.NeighbourRead, ["itens_lidos"] = scope.ItemsRead }
            : null,
    };

    private static JsonObject ResolutionOf(DatasetResolution resolution) => new()
    {
        ["tipo"] = "arbitragem",
        ["codigo"] = resolution.Item,
        ["leitura_escolhida"] = resolution.Chosen,
        ["nao_decidivel"] = resolution.Chosen is null,
        ["motivo"] = resolution.Motive,
        ["motivo_de_nao_decidir"] = resolution.UndecidedReason,
    };
}
