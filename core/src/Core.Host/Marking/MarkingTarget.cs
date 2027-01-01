using Core.Annotation;
using Core.Boundary.Text;
using Core.Host.Endpoints;
using Core.Persistence.Content;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Content.Reading;

namespace Core.Host.Marking;

/// <summary>What an annotation is of, asked of the database under the grant of the person: whether the target is theirs to annotate, and where in the text its spans fall.</summary>
internal static class MarkingTarget
{
    /// <summary>Whether the item is in the queue of the person to be read, or at least one item of the conversation is assigned to them, in the domain of the session.</summary>
    internal static async Task<bool> IsMineAsync(Annotations store, WorkList queue, ServedForm target, CancellationToken cancellationToken) => target.Batch is { } batch
        ? await store.ReachesConversationAsync(target.Reader, target.Domain, batch, cancellationToken).ConfigureAwait(false)
        : await queue.ReachAsync(target.Domain, target.Reader, target.Item ?? 0, cancellationToken).ConfigureAwait(false) is ItemReach.FirstReading or ItemReach.SecondReading;

    /// <summary>
    /// Where the spans selected fall in the text the form was opened on, in the order given, or why the first wrong one is refused; neither when the text could not be opened. The form
    /// of the item is asked before the text is opened, so that spans never admitted read nothing; the text is opened once for them all, and for none it is not.
    /// </summary>
    /// <param name="desk">Reads the outline and the text of the item, the reading recorded.</param>
    /// <param name="served">What the load of the form served.</param>
    /// <param name="selected">The spans, in the indexes of the browser.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    internal static async Task<(IReadOnlyList<AnnotationSpan>? Spans, AnnotationDefect? Defect)> SpansAsync(
        ReadingDesk desk, ServedForm served, IReadOnlyList<SelectedSpan> selected, CancellationToken cancellationToken)
    {
        var item = served.Item ?? 0;
        var outline = await desk.OutlineAsync(served.Reader, served.Domain, item, cancellationToken).ConfigureAwait(false);
        if (!SpanRule.Admits(outline?.Parts.FirstOrDefault(part => part.ItemId == item)?.Form))
        {
            return (null, AnnotationDefect.SpanNotAdmitted);
        }

        if (served.Clearance is not { } clearance)
        {
            return (null, AnnotationDefect.TextChanged);
        }

        if (selected.Count == 0)
        {
            return ([], null);
        }

        var block = await desk.OpenAsync(served.Reader, served.Domain, [item], cancellationToken).ConfigureAwait(false);
        if (block is not { Outcome: ContentReadOutcome.Read })
        {
            return (null, null);
        }

        if (block.Items[0].Text is not { } text)
        {
            return (null, AnnotationDefect.TextChanged);
        }

        List<SpanVerdict> verdicts = [.. selected.Select(span => SpanRule.Judge(text, span, new TextBoundaries()))];
        return verdicts.Find(verdict => verdict.Defect is not null) is { } refused
            ? (null, refused.Defect)
            : ([.. verdicts.Select(verdict => new AnnotationSpan(verdict.Start, verdict.End, clearance))], null);
    }
}
