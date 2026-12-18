namespace Core.Annotation;

/// <summary>A change the file of a new version declares of a category the version before had.</summary>
/// <param name="Category">The identifier of the category, which is not in the file any more when it was removed.</param>
/// <param name="Kind">What became of it.</param>
public sealed record TaxonomyChange(string Category, TaxonomyChangeKind Kind);
