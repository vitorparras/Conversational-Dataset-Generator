namespace Core.Annotation;

/// <summary>The label to write, or the defect that refuses it; never both.</summary>
/// <param name="Label">The label as it is written, when accepted.</param>
/// <param name="Defect">What refuses the annotation, when refused.</param>
public sealed record AnnotationVerdict(AnnotationLabel? Label, AnnotationDefect? Defect);
