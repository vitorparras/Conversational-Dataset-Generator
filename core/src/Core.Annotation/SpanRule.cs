using Core.Boundary.Contracts;

namespace Core.Annotation;

/// <summary>
/// Judges the span of an annotation (requirement 009): only the labeled sequence is annotated by span, and a span out of the text, inverted or that cuts a character in two is
/// refused, never moved to the nearest. The index of the browser becomes code points here and nowhere else, by the converter of the core.
/// </summary>
public static class SpanRule
{
    /// <summary>The form annotated by span, by the name the ingestion gives it.</summary>
    public const string LabeledSequence = "labeled_sequence";

    /// <summary>Whether an item of the form is annotated by span; an item with no declared form is not.</summary>
    /// <param name="form">The form of the item.</param>
    public static bool Admits(string? form) => string.Equals(form, LabeledSequence, StringComparison.Ordinal);

    /// <summary>The span in code points, or the first defect found.</summary>
    /// <param name="text">The text the browser showed.</param>
    /// <param name="span">The span selected, in the indexes of the browser.</param>
    /// <param name="boundaries">The converter of the core.</param>
    public static SpanVerdict Judge(string text, SelectedSpan span, ITextBoundaries boundaries)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(span);
        ArgumentNullException.ThrowIfNull(boundaries);
        if (LimitDefect(text, span, boundaries) is { } defect)
        {
            return new SpanVerdict(0, 0, defect);
        }

        return new SpanVerdict(boundaries.CodePointCount(text[..span.Start]), boundaries.CodePointCount(text[..span.End]), null);
    }

    private static AnnotationDefect? LimitDefect(string text, SelectedSpan span, ITextBoundaries boundaries)
    {
        if (span.Start < 0 || span.End < 0 || span.Start > text.Length || span.End > text.Length)
        {
            return AnnotationDefect.SpanOutside;
        }

        if (span.Start >= span.End)
        {
            return AnnotationDefect.SpanInverted;
        }

        return boundaries.SplitsPair(text, span.Start) || boundaries.SplitsPair(text, span.End) ? AnnotationDefect.SpanInsidePair : null;
    }
}
