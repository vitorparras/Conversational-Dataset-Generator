namespace Core.Annotation;

/// <summary>
/// The taxonomy of one domain as its file declares it (decision 0004): the categories in the order of the file, which is the order the tie of the principal follows, the axes of the
/// dimensions (decision 0022), each with its closed values, and the closed list of the reasons a person gives when it was not possible to decide. No category is known to the code.
/// </summary>
/// <param name="Version">The version the file declares, which every annotation made under it names.</param>
/// <param name="Categories">The categories, in the order of the file.</param>
/// <param name="Axes">The axes of the dimensions; empty when the domain has none.</param>
/// <param name="UndecidedReasons">The reasons for "it was not possible to decide".</param>
/// <param name="Changes">What became of the categories of the version before that changed or are gone; null when the file declares nothing of it.</param>
public sealed record Taxonomy(
    string Version,
    IReadOnlyList<TaxonomyCategory> Categories,
    IReadOnlyList<DimensionAxis> Axes,
    IReadOnlyList<TaxonomyOption> UndecidedReasons,
    IReadOnlyList<TaxonomyChange>? Changes = null);
