using System.Text.Json.Nodes;

namespace Core.Export.Writing;

/// <summary>The whole version of the taxonomy, without the examples taken from the screens, and how many of them each category lost.</summary>
internal static class DatasetTaxonomyFile
{
    private static readonly string[] Examples = ["includes", "excludes"];

    internal static DatasetFile Of(DatasetTaxonomy taxonomy)
    {
        var document = JsonNode.Parse(taxonomy.Document)!.AsObject();
        var withdrawn = new JsonArray();
        foreach (var category in document["categories"]!.AsArray().Select(category => category!.AsObject()))
        {
            var id = category["id"]!.GetValue<string>();
            if (taxonomy.Withheld.Contains(id, StringComparer.Ordinal))
            {
                withdrawn.Add(new JsonObject { ["categoria"] = id, ["exemplos"] = Examples.Sum(name => category[name]!.AsArray().Count) });
                Array.ForEach(Examples, name => category[name] = new JsonArray());
            }
        }

        document["exemplos_retirados"] = withdrawn;
        return DatasetJson.File("taxonomia.json", document);
    }
}
