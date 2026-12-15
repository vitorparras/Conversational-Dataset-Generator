namespace Core.Annotation;

/// <summary>The span to write, its limits in code points, or the defect that refuses it.</summary>
/// <param name="Start">The code points before the span.</param>
/// <param name="End">The code points up to the end of the span.</param>
/// <param name="Defect">What is wrong with the span; none when it is right, and then the limits are the ones to write.</param>
public sealed record SpanVerdict(int Start, int End, AnnotationDefect? Defect);
