namespace Core.Annotation;

/// <summary>
/// Judges the reading of an item by its spans, sent whole: each span holds a label of its own, judged as the one of an item is, and one defect refuses them all. A reading with no span
/// is an answer, and "not decided" is of the whole item and goes with none. Spans may overlap; only the same limits twice are refused.
/// </summary>
public static class SpanReadingCheck
{
    /// <summary>How many spans a reading holds at most: each is an event of the chain, which the whole system waits for while the reading is written.</summary>
    public const int MostSpans = 500;

    /// <summary>The labels to write, or the first defect found.</summary>
    /// <param name="version">The taxonomy in force for the domain of the session.</param>
    /// <param name="request">What who annotates sent, with its spans.</param>
    public static SpanReadingVerdict Judge(Taxonomy version, AnnotationRequest request)
    {
        var spans = request.Spans ?? [];
        if (ListDefect(request, spans) is { } wrong)
        {
            return new SpanReadingVerdict(null, wrong);
        }

        if (request.Undecided is not null)
        {
            return AnnotationCheck.Judge(version, request).Defect is { } defect ? new SpanReadingVerdict(null, defect) : new SpanReadingVerdict([], null);
        }

        List<AnnotationVerdict> verdicts = [.. spans.Select(span => AnnotationCheck.Judge(version, LabelOf(span)))];
        return verdicts.Find(verdict => verdict.Defect is not null) is { } refused
            ? new SpanReadingVerdict(null, refused.Defect)
            : new SpanReadingVerdict([.. verdicts.Select(verdict => verdict.Label!)], null);
    }

    private static AnnotationDefect? ListDefect(AnnotationRequest request, IReadOnlyList<LabelledSpan> spans)
    {
        if (request.Corrects is not null)
        {
            return AnnotationDefect.SpanCorrected;
        }

        if (spans.Count > MostSpans)
        {
            return AnnotationDefect.TooManySpans;
        }

        if (request.Undecided is not null)
        {
            return spans.Count > 0 ? AnnotationDefect.UndecidedWithLabels : null;
        }

        if (request.Categories.Count > 0 || request.Principals.Count > 0 || request.Tie || request.Axes.Count > 0)
        {
            return AnnotationDefect.LabelOutsideSpans;
        }

        return spans.DistinctBy(span => (span.Start, span.End)).Count() < spans.Count ? AnnotationDefect.SpanRepeated : null;
    }

    private static AnnotationRequest LabelOf(LabelledSpan span) => new() { Categories = span.Categories, Principals = span.Principals, Tie = span.Tie, Axes = span.Axes };
}
