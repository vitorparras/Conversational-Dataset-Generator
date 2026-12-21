namespace Core.Annotation;

/// <summary>What is kept of the categories of a version recorded, which a new one is compared with.</summary>
/// <param name="Version">The version.</param>
/// <param name="Digests">The digest of each category, as <see cref="TaxonomyComparison.DigestsOf"/> made them; null when it was recorded before they were kept.</param>
public sealed record RecordedCategories(string Version, string? Digests);
