using System.Text;
using System.Text.Json;
using Core.Boundary.Contracts;
using Core.Boundary.Text;
using Core.Export.Auditing;
using Core.Ingestion.Contracts.Residue;
using Core.Ingestion.Sanitizing;

namespace Core.Export.Tests.Auditing;

/// <summary>The audit over synthetic files, with the detectors the core runs. The code of an item and the names are made up, and none looks like a person's.</summary>
internal static class Auditing
{
    internal const string Item = "ZQXABCDEFGHJKLMN";
    internal const string OtherItem = "ZQXNMLKJHGFEDCBA";
    internal const string Name = "Zqxana Qzvíla";
    internal const string Document = "000.000.000-01";

    /// <summary>Every file of the content of the dataset, by the names of its format.</summary>
    internal static readonly string[] Content =
        ["itens.jsonl", "anotacoes.jsonl", "arbitragens.jsonl", "fora.jsonl", "campanha.json", "taxonomia.json", "medidas.json", "ficha.md", "sanitizacao.jsonl", "RESUMOS"];

    internal static readonly AuditKnowledge Nothing = new(new Dictionary<string, IReadOnlyCollection<string>>(), new Dictionary<string, IReadOnlyList<Occurrence>>(), []);

    internal static readonly AuditKnowledge Named = Nothing with
    {
        Names = new Dictionary<string, IReadOnlyCollection<string>> { [Item] = [Name], [OtherItem] = ["Vruxo"] },
    };

    internal static ResidueReport Report(AuditKnowledge knowledge, params AuditedFile[] files) =>
        new ResidueAudit(new ResidueForms(new TextBoundaries()), new TextBoundaries()).Find(files, knowledge);

    /// <summary>The findings in the text of one item, each by its place and kind.</summary>
    internal static IReadOnlyList<ResidueFinding> Found(string text, AuditKnowledge? knowledge = null) => Report(knowledge ?? Nothing, Items(text)).Findings;

    internal static AuditedFile Items(params string[] texts) =>
        File("itens.jsonl", string.Concat(texts.Select(text => JsonSerializer.Serialize(new { codigo = Item, texto = text }) + "\n")));

    internal static AuditedFile File(string name, string content) => new(name, Encoding.UTF8.GetBytes(content));
}
