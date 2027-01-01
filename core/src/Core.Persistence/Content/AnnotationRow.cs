namespace Core.Persistence.Content;

/// <summary>
/// An annotation of an item, of a span of it or of a material as a whole, as the core writes it: the domain, the author and the version come from the session and from the load, never from who annotates. Decided, it has the
/// categories in the order of the version, one per line, its principal and whether a tie derived it, and one value per axis as axis/value per line; undecided, only the reason.
/// </summary>
/// <param name="DomainId">The domain of the session.</param>
/// <param name="AuthorId">The person of the session.</param>
/// <param name="TaxonomyVersion">The version of the taxonomy in force for the domain.</param>
/// <param name="ItemId">The item annotated, whole or by a span; none when the target is the whole material.</param>
public sealed record AnnotationRow(int DomainId, long AuthorId, string TaxonomyVersion, long? ItemId)
{
    /// <summary>The scope it was made in, as the core derived it from what the person opened.</summary>
    public required AnnotationScope Scope { get; init; }

    /// <summary>The campaign of the form it was marked in; none when no campaign was open.</summary>
    public long? Campaign { get; init; }

    /// <summary>The batch of the material annotated as a whole; none when the target is an item.</summary>
    public long? BatchId { get; init; }

    /// <summary>The span of the item annotated; none when the target is the whole item or the whole material.</summary>
    public AnnotationSpan? Span { get; init; }

    /// <summary>The reading of the item the span was marked in; none when the target is no span, or when the span corrects another.</summary>
    public long? Reading { get; init; }

    /// <summary>The categories, in the order of the version, one per line; none when undecided.</summary>
    public string? Categories { get; init; }

    /// <summary>The principal category, one of the categories; none when undecided.</summary>
    public string? Principal { get; init; }

    /// <summary>Whether a tie derived the principal, the first of the categories in the order of the version; none when undecided.</summary>
    public bool? PrincipalDerived { get; init; }

    /// <summary>The value of each axis, as axis/value, one per line; none when the version has no axis or the annotation is undecided.</summary>
    public string? AxisValues { get; init; }

    /// <summary>Why the person did not decide, one of the reasons of the version; none when decided.</summary>
    public string? UndecidedReason { get; init; }

    /// <summary>The spans that supported it, one per line, as <see cref="AnnotationSupport"/> writes them; none when the support is the whole it is of.</summary>
    public string? Support { get; init; }

    /// <summary>The annotation of the same person on the same target that this one corrects; none when it corrects nothing.</summary>
    public long? Corrects { get; init; }

    /// <summary>Where the label came from, as the core derived it: created, accepted or corrected.</summary>
    public string Provenance { get; init; } = "created";

    /// <summary>The version of the mechanism whose suggestion the label took; none when the person created it.</summary>
    public string? SuggestionVersion { get; init; }
}
