using System.Security.Cryptography;
using System.Text.Json;

namespace Core.Annotation;

/// <summary>
/// Compares a new version of a taxonomy with the ones recorded, of which only a digest of the text of each category is kept: a category gone since the last one, or whose definition,
/// includes or excludes are others than in the last one that had it, must have its change declared in the file. It asks only that the change be said, and never judges whether the kind
/// said is the fair one.
/// </summary>
public static class TaxonomyComparison
{
    /// <summary>The digest of each category, one per line as id=sha256, over its definition, its includes and its excludes: not its label, its key nor its parent.</summary>
    /// <param name="taxonomy">The taxonomy.</param>
    public static string DigestsOf(Taxonomy taxonomy)
    {
        ArgumentNullException.ThrowIfNull(taxonomy);
        return string.Join('\n', taxonomy.Categories.Select(category => category.Id + "=" + DigestOf(category)));
    }

    /// <summary>What the file lacks or says wrong of the changes since the versions recorded, each category named; empty when the version may come into force.</summary>
    /// <param name="taxonomy">The new version.</param>
    /// <param name="recorded">The versions recorded, the last first; with none, there is nothing to compare.</param>
    /// <param name="annotated">Whether the domain has an annotation; with none, no change has to be declared.</param>
    public static IReadOnlyList<string> DefectsOf(Taxonomy taxonomy, IReadOnlyList<RecordedCategories> recorded, bool annotated)
    {
        ArgumentNullException.ThrowIfNull(taxonomy);
        ArgumentNullException.ThrowIfNull(recorded);
        if (recorded.Count == 0)
        {
            return [];
        }

        var last = recorded[0];
        if (last.Digests is null)
        {
            return annotated
                ? [$"a versão gravada '{last.Version}' ainda não tem o resumo das categorias, e o domínio já tem anotação; suba uma vez com o arquivo dela, e depois com o da versão '{taxonomy.Version}'"]
                : [];
        }

        var current = taxonomy.Categories.ToDictionary(category => category.Id, DigestOf, StringComparer.Ordinal);
        var declared = (taxonomy.Changes ?? []).ToDictionary(change => change.Category, change => change.Kind, StringComparer.Ordinal);
        var defects = new List<string>();
        foreach (var (id, digest, version) in recorded.SelectMany(LinesOf).DistinctBy(line => line.Id))
        {
            // One already gone in the last version owes nothing for being absent; the last text it had is what it is compared with when it comes back.
            var gone = !current.TryGetValue(id, out var now);
            if (gone ? version != last.Version : now == digest)
            {
                continue;
            }

            if (declared.Remove(id, out var kind) ? !Fits(kind, gone) : annotated)
            {
                defects.Add(gone
                    ? $"categoria '{id}' sumiu desde a versão '{version}'; declare-a em \"changes\" como 'removida' ou 'dividida'"
                    : $"categoria '{id}' mudou de definição, \"includes\" ou \"excludes\" desde a versão '{version}'; declare-a em \"changes\" como 'esclarecida', 'redefinida' ou 'dividida'");
            }
        }

        defects.AddRange(declared.Keys.Select(id => $"categoria '{id}' está em \"changes\", mas não mudou nem sumiu desde a versão '{last.Version}'; tire-a de lá"));
        return defects;
    }

    private static IEnumerable<(string Id, string Digest, string Version)> LinesOf(RecordedCategories recorded) =>
        recorded.Digests?.Split('\n').Select(line => line.Split('=')).Select(parts => (parts[0], parts[1], recorded.Version)) ?? [];

    private static bool Fits(TaxonomyChangeKind kind, bool gone) => kind == TaxonomyChangeKind.Split || (kind == TaxonomyChangeKind.Removed) == gone;

    // The JSON of the three members keeps apart what a plain join would not: a text moved from the includes to the excludes is another category.
    private static string DigestOf(TaxonomyCategory category) =>
        Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { category.Definition, category.Includes, category.Excludes })));
}
