using Core.Annotation;
using Core.Persistence.Content;

namespace Core.Host.Marking;

/// <summary>What came of a label sent to be recorded: the defect that refused it before anything was written, or what the writing answered.</summary>
/// <param name="Defect">What is wrong with the label; none when it was judged good.</param>
/// <param name="Result">What the writing answered; none when the label was refused.</param>
internal sealed record MarkingAnswer(AnnotationDefect? Defect, AnnotationResult? Result);
