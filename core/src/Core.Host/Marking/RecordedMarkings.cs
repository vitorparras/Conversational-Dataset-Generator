using Core.Annotation;
using Core.Persistence.Content;

namespace Core.Host.Marking;

/// <summary>
/// The annotations one load of the form recorded: the same annotation sent again, even at once, shares the answer of the first; another content is another annotation, and what wrote
/// nothing is forgotten and can be sent again. What was read between two sendings does not make them two annotations: the first keeps the scope it was recorded with. A load keeps a
/// bounded number of them, and past it the oldest is forgotten.
/// </summary>
internal sealed class RecordedMarkings
{
    /// <summary>The scope of a row not yet read for, which no two sendings are told apart by.</summary>
    internal static readonly AnnotationScope AnyScope = new(null, null, null, 0);

    /// <summary>How many annotations a load keeps.</summary>
    private const int Limit = 100;

    private readonly Lock turn = new();

    // The span is told by what was selected and not by where it falls, which only the text says: under one load the two are the same.
    private readonly OrderedDictionary<(AnnotationRow Row, SelectedSpan? Selected), Task<MarkingAnswer>> recordings = [];

    /// <summary>The answer of the same annotation, when it is being recorded or was recorded; otherwise none.</summary>
    internal Task<MarkingAnswer>? Of(AnnotationRow row, SelectedSpan? selected)
    {
        lock (turn)
        {
            return recordings.GetValueOrDefault(Same(row, selected));
        }
    }

    /// <summary>Records the annotation, unless the same one is being recorded or was recorded, whose answer this sending then shares.</summary>
    internal Task<MarkingAnswer> RecordOnceAsync(AnnotationRow row, SelectedSpan? selected, Func<Task<MarkingAnswer>> record)
    {
        var same = Same(row, selected);
        lock (turn)
        {
            if (!recordings.TryGetValue(same, out var recording))
            {
                if (recordings.Count >= Limit && recordings.FirstOrDefault(kept => kept.Value.IsCompleted) is { Value: not null } oldest)
                {
                    _ = recordings.Remove(oldest.Key);
                }

                recording = RunAsync(same, record);
                recordings[same] = recording;
            }

            return recording;
        }
    }

    private static (AnnotationRow, SelectedSpan?) Same(AnnotationRow row, SelectedSpan? selected) => (row with { Scope = AnyScope, Span = null }, selected);

    private async Task<MarkingAnswer> RunAsync((AnnotationRow, SelectedSpan?) same, Func<Task<MarkingAnswer>> record)
    {
        // The recording is kept before it can end, so that forgetting it always finds it.
        await Task.Yield();
        var recorded = false;
        try
        {
            var answer = await record();
            recorded = answer.Result?.Outcome == AnnotationOutcome.Recorded;
            return answer;
        }
        finally
        {
            if (!recorded)
            {
                Forget(same);
            }
        }
    }

    private void Forget((AnnotationRow, SelectedSpan?) same)
    {
        lock (turn)
        {
            _ = recordings.Remove(same);
        }
    }
}
