using Core.Annotation;

namespace Core.Host.Endpoints;

/// <summary>
/// What a person sends to annotate a whole item: the item, the categories and the principal or the tie, a value per axis, or "not decided" with the reason; and the annotation it
/// corrects, when it corrects one. The domain, the author and the version are not among it, and the host refuses a member it does not know.
/// </summary>
/// <param name="Item">The item annotated, of the domain of the session.</param>
internal sealed record AnnotationAsked(long Item)
{
    /// <summary>The categories, in any order.</summary>
    public IReadOnlyList<string> Categories { get; init; } = [];

    /// <summary>The principal, one of the categories.</summary>
    public IReadOnlyList<string> Principals { get; init; } = [];

    /// <summary>Whether the person declares a tie among the categories.</summary>
    public bool Tie { get; init; }

    /// <summary>The value of each axis, by the axis.</summary>
    public IReadOnlyDictionary<string, string> Axes { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>The reason for not deciding, from the list of the version.</summary>
    public string? Undecided { get; init; }

    /// <summary>The annotation of the same item this one corrects.</summary>
    public long? Corrects { get; init; }

    /// <summary>What the core judges: the label, without the item and the correction.</summary>
    internal AnnotationRequest Request() => new() { Categories = Categories, Principals = Principals, Tie = Tie, Axes = Axes, Undecided = Undecided };
}
