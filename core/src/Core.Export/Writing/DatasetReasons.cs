using System.Text.Json.Nodes;

namespace Core.Export.Writing;

/// <summary>The words for why items stay out. An item with no content is said to have none available, never why it lost it.</summary>
internal static class DatasetReasons
{
    private const string OfTheTaxonomy = "reason:";

    internal static JsonArray ListOf(IEnumerable<ExportCount> reasons) => DatasetJson.List(reasons.Select(reason => (Words: WordsOf(reason.Name), reason.Items))
        .OrderBy(reason => reason.Words, StringComparer.Ordinal).Select(reason => new JsonObject { ["motivo"] = reason.Words, ["itens"] = reason.Items }));

    private static string WordsOf(string reason) => reason switch
    {
        ExportItem.Stricter => "condição de uso mais restrita que a do contrato",
        ExportItem.Emptied => "sem conteúdo disponível",
        "neither" => "não decidível: nenhuma das leituras serve",
        "several" => "não decidível: leituras com motivos diferentes",
        _ when reason.StartsWith(OfTheTaxonomy, StringComparison.Ordinal) => "não decidível: " + reason[OfTheTaxonomy.Length..],
        _ => throw new ArgumentOutOfRangeException(nameof(reason), "A reason with no words for it."),
    };
}
