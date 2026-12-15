namespace Core.Annotation;

/// <summary>
/// What who annotates sends of an annotation: the item, the categories and the principal, or the tie, and one value per axis; or "not decided" with its reason; and the annotation
/// it corrects, when it corrects one; and the load of the form. The domain, the author, the version and the moment are never among it, and a provenance sent is never used.
/// </summary>
/// <param name="Item">The item annotated, of the domain of the session.</param>
public sealed record AnnotationRequest(long Item)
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

    /// <summary>The annotation of the same item, by the same person, this one corrects.</summary>
    public long? Corrects { get; init; }

    /// <summary>The load of the form the label was chosen on, which says what was suggested there.</summary>
    public string? Load { get; init; }

    /// <summary>A provenance the sender declares: accepted so that it is not refused, and never read, since the core derives it.</summary>
    public string? Provenance { get; init; }
}
