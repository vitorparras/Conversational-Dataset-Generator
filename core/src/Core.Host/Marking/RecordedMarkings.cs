using Core.Persistence.Content;

namespace Core.Host.Marking;

/// <summary>
/// The annotations one load of the form recorded: the same annotation sent again, even at once, shares the answer of the first; another content is another annotation, and what wrote
/// nothing is forgotten and can be sent again. What was read between two sendings does not make them two annotations: the first keeps the scope it was recorded with.
/// </summary>
internal sealed class RecordedMarkings
{
    private static readonly AnnotationScope AnyScope = new(null, null, null, 0);

    private readonly Lock turn = new();

    private readonly Dictionary<AnnotationRow, Task<MarkingAnswer>> recordings = [];

    /// <summary>Records the annotation, unless the same one is being recorded or was recorded, whose answer this sending then shares.</summary>
    internal Task<MarkingAnswer> RecordOnceAsync(AnnotationRow row, Func<Task<MarkingAnswer>> record)
    {
        var same = row with { Scope = AnyScope };
        lock (turn)
        {
            if (!recordings.TryGetValue(same, out var recording))
            {
                recording = RunAsync(same, record);
                recordings[same] = recording;
            }

            return recording;
        }
    }

    private async Task<MarkingAnswer> RunAsync(AnnotationRow row, Func<Task<MarkingAnswer>> record)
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
                Forget(row);
            }
        }
    }

    private void Forget(AnnotationRow row)
    {
        lock (turn)
        {
            _ = recordings.Remove(row);
        }
    }
}
