namespace Core.Annotation;

/// <summary>The labels to write, or the defect that refuses the whole reading; never both.</summary>
/// <param name="Labels">The label of each span, in the order they were sent, when accepted; none of them when nothing is marked in the item or the reading did not decide.</param>
/// <param name="Defect">What refuses the reading, when refused.</param>
public sealed record SpanReadingVerdict(IReadOnlyList<AnnotationLabel>? Labels, AnnotationDefect? Defect);
