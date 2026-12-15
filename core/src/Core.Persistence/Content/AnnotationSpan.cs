namespace Core.Persistence.Content;

/// <summary>The span of an item an annotation is of, with the clearance of the text its limits were measured on, which a change of the text takes away.</summary>
/// <param name="Start">The code points before the span.</param>
/// <param name="End">The code points up to the end of the span.</param>
/// <param name="Clearance">The clearance of the item when the text was shown.</param>
public sealed record AnnotationSpan(int Start, int End, long Clearance);
