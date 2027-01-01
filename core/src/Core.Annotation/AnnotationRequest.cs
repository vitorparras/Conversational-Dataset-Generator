using System.Text.Json;

namespace Core.Annotation;

/// <summary>
/// What who annotates sends of an annotation: the target, which is an item, its spans or a conversation; the categories and the principal, or the tie, and one value per axis, of the
/// target or of each span; or "not decided" with its reason; and the annotation it corrects, when it corrects one; and the load of the form. The domain, the author, the version and the moment are never among
/// it, and a provenance or a scope sent is never used.
/// </summary>
public sealed record AnnotationRequest
{
    /// <summary>The item annotated, of the domain of the session; none when the target is a conversation.</summary>
    public long? Item { get; init; }

    /// <summary>The conversation annotated as a whole, of the domain of the session; none when the target is an item or its spans.</summary>
    public long? Conversation { get; init; }

    /// <summary>The spans of the item, each with its label, sent together as the whole reading of it: an empty list says the item was read and nothing is marked in it; none when the target is the whole item or a conversation.</summary>
    public IReadOnlyList<LabelledSpan>? Spans { get; init; }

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

    /// <summary>The annotation of the same target, by the same person, this one corrects.</summary>
    public long? Corrects { get; init; }

    /// <summary>The load of the form the label was chosen on, which says what was suggested there.</summary>
    public string? Load { get; init; }

    /// <summary>A provenance the sender declares: accepted in any type so that it is not refused, and never read, since the core derives it.</summary>
    public JsonElement? Provenance { get; init; }

    /// <summary>A scope of the reading the sender declares: accepted so that it is not refused, and never read, since the core derives it.</summary>
    public JsonElement? Scope { get; init; }

    /// <summary>A support the sender declares: accepted in any type so that its refusal names it, since the units are marked only on the screen and the route records the whole.</summary>
    public JsonElement? Support { get; init; }
}
