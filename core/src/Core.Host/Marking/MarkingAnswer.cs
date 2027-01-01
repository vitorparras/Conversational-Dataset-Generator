using Core.Annotation;
using Core.Persistence.Content;

namespace Core.Host.Marking;

/// <summary>What became of a label sent: a defect the core named, or what the database answered; neither when the text the spans fall in could not be opened.</summary>
/// <param name="Defect">What was wrong with the label, of which nothing was written.</param>
/// <param name="Result">What the database answered to the row.</param>
internal sealed record MarkingAnswer(AnnotationDefect? Defect, AnnotationResult? Result)
{
    /// <summary>The row sent to the database; none when it was not asked.</summary>
    public AnnotationRow? Row { get; init; }

    /// <summary>How many spans went with the reading of the item; none when the annotation is of a whole.</summary>
    public int? Spans { get; init; }
}
