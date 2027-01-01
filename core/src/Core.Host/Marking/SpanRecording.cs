using Core.Annotation;
using Core.Persistence.Content;

namespace Core.Host.Marking;

/// <summary>
/// Records the reading of an item by its spans, asked in the order the annotation of a whole is: the load of the form, the label of every span, the same reading sent again, the queue
/// of the person, where the spans fall, and then all of it or nothing.
/// </summary>
internal static class SpanRecording
{
    /// <summary>Records the spans asked of the item, which may be none; an item not in the queue of the person answers as one that does not exist.</summary>
    internal static async Task<MarkingAnswer> RecordAsync(MarkingParts parts, ServedForm target, AnnotationRequest asked, CancellationToken cancellationToken)
    {
        var served = parts.Forms.Of(asked.Load, target);
        var verdict = SpanReadingCheck.Judge(parts.InForce, asked);
        var header = served is null ? null : MarkingRecording.RowOf(served, parts.InForce.Version, new AnnotationLabel([], null, null, [], asked.Undecided));
        List<SelectedSpan> selected = [.. (asked.Spans ?? []).Select(span => new SelectedSpan(span.Start, span.End))];
        List<AnnotationRow>? rows = served is null || verdict.Labels is not { } labels
            ? null
            : [.. labels.Select(label => MarkingRecording.RowOf(served, parts.InForce.Version, label))];
        var told = rows is null ? null : ToldOf(selected, rows);
        if (header is not null && told is not null && parts.Forms.RecordedOf(asked.Load, target, header, told) is { } earlier)
        {
            return await earlier.ConfigureAwait(false);
        }

        if (!await MarkingTarget.IsMineAsync(parts.Store, parts.Queue, target, cancellationToken).ConfigureAwait(false))
        {
            return new MarkingAnswer(null, new AnnotationResult(AnnotationOutcome.ItemNotFound));
        }

        if (served is null || header is null)
        {
            return MarkingRecording.Refused(AnnotationDefect.LoadRefused);
        }

        if (rows is null)
        {
            return MarkingRecording.Refused(verdict.Defect);
        }

        var (spans, misplaced) = await MarkingTarget.SpansAsync(parts.Reading, served, selected, cancellationToken).ConfigureAwait(false);
        if (spans is null || served.Clearance is not { } clearance)
        {
            return MarkingRecording.Refused(misplaced);
        }

        if (await MarkingScope.OfAsync(parts.Reading, served, cancellationToken).ConfigureAwait(false) is not { } scope)
        {
            return new MarkingAnswer(null, new AnnotationResult(AnnotationOutcome.ItemNotFound));
        }

        var reading = new SpanReading(header, clearance, [.. rows.Zip(spans, (row, span) => row with { Scope = scope, Span = span })]);

        // The sendings of the same reading share one recording, which must not be cancelled with the request of the first.
        return await parts.Forms.RecordOnceAsync(asked.Load, target, header, told, RecordedAsync).ConfigureAwait(false);

        async Task<MarkingAnswer> RecordedAsync() =>
            new(null, await parts.Store.RecordReadingAsync(reading, CancellationToken.None).ConfigureAwait(false)) { Row = header, Spans = spans.Count };
    }

    /// <summary>The spans and their labels as one text, the same whatever the order they were sent in.</summary>
    private static string ToldOf(List<SelectedSpan> selected, List<AnnotationRow> rows) => string.Join(
        '\n',
        selected.Zip(rows).OrderBy(one => one.First.Start).ThenBy(one => one.First.End)
            .Select(one => $"{one.First.Start}-{one.First.End}|{one.Second.Categories}|{one.Second.Principal}|{one.Second.PrincipalDerived}|{one.Second.AxisValues}"));
}
