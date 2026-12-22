using Core.Annotation;
using Core.Persistence.Content;
using Core.Persistence.Content.Assigning;

namespace Core.Host.Marking;

/// <summary>
/// The one way an annotation is recorded, which the route and the screen call: the target has to be of the person, the load has to be known for that target, the core judges the label
/// against the version in force, the provenance comes from what the load served, and the same annotation sent again with its load answers as the first, even after the target left the person.
/// </summary>
internal static class MarkingRecording
{
    /// <summary>Records the label asked for the target; a target not in the queue of the person answers as one that does not exist.</summary>
    internal static async Task<MarkingAnswer> RecordAsync(MarkingParts parts, ServedForm target, AnnotationRequest asked, CancellationToken cancellationToken)
    {
        if (AnnotationCheck.TargetDefect(asked) is { } unclear)
        {
            return Refused(unclear);
        }

        var served = parts.Forms.Of(asked.Load, target);
        var verdict = AnnotationCheck.Judge(parts.InForce, asked);
        var judged = served is not null && verdict.Label is { } label
            ? RowOf(served, parts.InForce.Version, label) with { Corrects = asked.Corrects, Support = parts.Support }
            : null;
        if (judged is not null && parts.Forms.RecordedOf(asked.Load, target, judged, asked.Span) is { } earlier)
        {
            return await earlier.ConfigureAwait(false);
        }

        if (!await MarkingTarget.IsMineAsync(parts.Store, parts.Queue, target, cancellationToken).ConfigureAwait(false))
        {
            return new MarkingAnswer(null, new AnnotationResult(AnnotationOutcome.ItemNotFound));
        }

        if (served is null)
        {
            return Refused(AnnotationDefect.LoadRefused);
        }

        if (judged is null)
        {
            return Refused(verdict.Defect);
        }

        var (span, misplaced) = asked.Span is { } selected ? await MarkingTarget.SpanAsync(parts.Reading, served, selected, cancellationToken).ConfigureAwait(false) : (null, null);
        if (asked.Span is not null && span is null)
        {
            return Refused(misplaced);
        }

        if (await MarkingScope.OfAsync(parts.Reading, served, cancellationToken).ConfigureAwait(false) is not { } scope)
        {
            return new MarkingAnswer(null, new AnnotationResult(AnnotationOutcome.ItemNotFound));
        }

        // An item that came back answers as a new one, which has no decision to correct.
        if (asked.Corrects is not null && target.Item is { } item
            && await parts.Queue.ReachAsync(target.Domain, target.Reader, item, cancellationToken).ConfigureAwait(false) == ItemReach.SecondReading)
        {
            return new MarkingAnswer(null, new AnnotationResult(AnnotationOutcome.CorrectedNotFound));
        }

        var row = judged with { Scope = scope, Span = span };

        // The sendings of the same annotation share one recording, which must not be cancelled with the request of the first.
        return await parts.Forms.RecordOnceAsync(
            asked.Load, target, row, asked.Span, async () => new MarkingAnswer(null, await parts.Store.RecordAsync(row, CancellationToken.None)) { Row = row }).ConfigureAwait(false);
    }

    private static MarkingAnswer Refused(AnnotationDefect? defect) => new(defect, null);

    private static string StoredAs(Provenance provenance) => provenance switch
    {
        Provenance.Accepted => "accepted",
        Provenance.Corrected => "corrected",
        _ => "created",
    };

    /// <summary>The row as the database keeps it, but for the scope and the span, which need the material: the lists one entry per line, in the order the core gave them, and the provenance
    /// the load gives the label.</summary>
    private static AnnotationRow RowOf(ServedForm served, string version, AnnotationLabel judged)
    {
        var provenance = ProvenanceRule.Of(served.Suggestion, judged);
        return new(served.Domain, served.Reader, version, served.Item)
        {
            BatchId = served.Batch,
            Campaign = served.Campaign,
            Scope = RecordedMarkings.AnyScope,
            Categories = judged.Categories.Count == 0 ? null : string.Join('\n', judged.Categories),
            Principal = judged.Principal,
            PrincipalDerived = judged.PrincipalDerived,
            AxisValues = judged.AxisValues.Count == 0 ? null : string.Join('\n', judged.AxisValues),
            UndecidedReason = judged.UndecidedReason,
            Provenance = StoredAs(provenance),
            SuggestionVersion = provenance == Provenance.Created ? null : served.Version,
        };
    }
}
