using Core.Persistence.Content;

namespace Core.Host.Marking;

/// <summary>
/// The annotations one load of the form recorded: the same annotation sent again, even at once, shares the answer of the first; another content is another annotation, and what wrote
/// nothing is forgotten and can be sent again.
/// </summary>
internal sealed class RecordedMarkings
{
    private readonly Lock turn = new();

    private readonly Dictionary<AnnotationRow, Task<MarkingAnswer>> recordings = [];

    /// <summary>Records the annotation, unless the same one is being recorded or was recorded, whose answer this sending then shares.</summary>
    internal Task<MarkingAnswer> RecordOnceAsync(AnnotationRow row, Func<Task<MarkingAnswer>> record)
    {
        lock (turn)
        {
            if (!recordings.TryGetValue(row, out var recording))
            {
                recording = RunAsync(row, record);
                recordings[row] = recording;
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
