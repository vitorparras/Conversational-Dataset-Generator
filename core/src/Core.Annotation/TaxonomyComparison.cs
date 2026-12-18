using System.Security.Cryptography;
using System.Text.Json;

namespace Core.Annotation;

/// <summary>
/// Compares a new version of a taxonomy with the last one recorded, of which only a digest of the text of each category is kept: a category gone, or whose definition, includes or
/// excludes are others, must have its change declared in the file. It asks only that the change be said, and never judges whether the kind said is the fair one.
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

    /// <summary>What the file lacks or says wrong of the changes since the last version recorded, each category named; empty when the version may come into force.</summary>
    /// <param name="taxonomy">The new version.</param>
    /// <param name="previousVersion">The last version recorded.</param>
    /// <param name="previousDigests">Its digests, as <see cref="DigestsOf"/> made them; null when it was recorded before they were kept.</param>
    /// <param name="annotated">Whether the domain has an annotation; with none, no change has to be declared.</param>
    public static IReadOnlyList<string> DefectsOf(Taxonomy taxonomy, string previousVersion, string? previousDigests, bool annotated)
    {
        ArgumentNullException.ThrowIfNull(taxonomy);
        if (previousDigests is null)
        {
            return annotated
                ? [$"a versão gravada '{previousVersion}' ainda não tem o resumo das categorias, e o domínio já tem anotação; suba uma vez com o arquivo dela, e depois com o da versão '{taxonomy.Version}'"]
                : [];
        }

        var current = taxonomy.Categories.ToDictionary(category => category.Id, DigestOf, StringComparer.Ordinal);
        var declared = (taxonomy.Changes ?? []).ToDictionary(change => change.Category, change => change.Kind, StringComparer.Ordinal);
        var defects = new List<string>();
        foreach (var (id, digest) in previousDigests.Split('\n').Select(line => line.Split('=')).Select(parts => (parts[0], parts[1])))
        {
            var gone = !current.TryGetValue(id, out var now);
            if (!gone && now == digest)
            {
                continue;
            }

            if (declared.Remove(id, out var kind) ? !Fits(kind, gone) : annotated)
            {
                defects.Add(gone
                    ? $"categoria '{id}' sumiu desde a versão '{previousVersion}'; declare-a em \"changes\" como 'removida' ou 'dividida'"
                    : $"categoria '{id}' mudou de definição, \"includes\" ou \"excludes\" desde a versão '{previousVersion}'; declare-a em \"changes\" como 'esclarecida', 'redefinida' ou 'dividida'");
            }
        }

        defects.AddRange(declared.Keys.Select(id => $"categoria '{id}' está em \"changes\", mas não mudou nem sumiu desde a versão '{previousVersion}'; tire-a de lá"));
        return defects;
    }

    private static bool Fits(TaxonomyChangeKind kind, bool gone) => kind == TaxonomyChangeKind.Split || (kind == TaxonomyChangeKind.Removed) == gone;

    // The JSON of the three members keeps apart what a plain join would not: a text moved from the includes to the excludes is another category.
    private static string DigestOf(TaxonomyCategory category) =>
        Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { category.Definition, category.Includes, category.Excludes })));
}
