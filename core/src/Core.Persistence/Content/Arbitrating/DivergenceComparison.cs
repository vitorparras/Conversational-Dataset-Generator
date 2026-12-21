namespace Core.Persistence.Content.Arbitrating;

/// <summary>The codes of what two readings of an item differ in, among what the campaign declared that counts; none when they do not diverge. Brought by who composes the application.</summary>
/// <param name="first">One reading.</param>
/// <param name="second">The other reading.</param>
/// <param name="categories">Whether the set of categories counts.</param>
/// <param name="principal">Whether the principal category counts.</param>
/// <param name="axes">Whether each dimension counts.</param>
public delegate IReadOnlyList<string> DivergenceComparison(AnnotationReading first, AnnotationReading second, bool categories, bool principal, bool axes);
