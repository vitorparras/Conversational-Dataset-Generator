namespace Core.Annotation;

/// <summary>What the start loaded from the folder: every taxonomy and no defect, or no taxonomy and the defects of all of them.</summary>
/// <param name="InForce">The taxonomies loaded, empty when any one is refused.</param>
/// <param name="Defects">The defects, each naming its domain and file.</param>
public sealed record TaxonomyLoad(IReadOnlyList<TaxonomyInForce> InForce, IReadOnlyList<string> Defects);
