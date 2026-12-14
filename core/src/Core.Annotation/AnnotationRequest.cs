namespace Core.Annotation;

/// <summary>
/// What who annotates sends of an annotation: the categories and the principal, or the tie, and one value per axis; or "not decided" with its reason. The domain, the author,
/// the version, the provenance and the moment are never among it.
/// </summary>
public sealed record AnnotationRequest
{
    /// <summary>The categories, in any order: the version gives the order they are written in.</summary>
    public IReadOnlyList<string> Categories { get; init; } = [];

    /// <summary>The principal, one of the categories; more than one, or one with the tie, is a defect.</summary>
    public IReadOnlyList<string> Principals { get; init; } = [];

    /// <summary>Whether who annotates declares a tie among the categories, which derives the principal from the order of the version.</summary>
    public bool Tie { get; init; }

    /// <summary>The value of each axis, by the axis.</summary>
    public IReadOnlyDictionary<string, string> Axes { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>Why who annotates does not decide, one of the reasons of the version; with it, no category, principal, tie or value goes.</summary>
    public string? Undecided { get; init; }
}
