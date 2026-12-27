using System.Text.Json.Nodes;
using Core.Ingestion.Contracts.Sanitizing;

namespace Core.Export.Writing;

/// <summary>The synthetic set of the sanitization as it leaves: the same bytes in every export, since nothing of a campaign is in it.</summary>
internal static class DatasetSanitizationFile
{
    internal static DatasetFile Of() => DatasetJson.Lines("sanitizacao.jsonl", SanitizationCases.All.Select(one => DatasetJson.Of(new JsonObject
    {
        ["regra"] = one.Step,
        ["entrada"] = one.Raw,
        ["ocorrencias"] = DatasetJson.List(one.Occurrences.Select(found => new JsonObject
        {
            ["inicio"] = found.Start,
            ["fim"] = found.End,
            ["tipo"] = found.Kind,
            ["classe"] = found.PartOfSpeech,
            ["funcao"] = found.SyntacticRole,
        })),
        ["saida"] = one.Sanitized,
    })));
}
