using Core.Persistence.Content;

namespace Core.Host.Marking;

/// <summary>One opening of the form on the screen, which records at most one annotation however many times its page is sent.</summary>
internal sealed class OpenedForm
{
    private readonly Lock turn = new();

    private Task<MarkingAnswer>? recording;

    internal OpenedForm(ServedForm target, string load)
    {
        Target = target;
        Load = load;
    }

    /// <summary>The person, the domain and the item it was shown for.</summary>
    internal ServedForm Target { get; }

    /// <summary>The load of the form, which never leaves the server.</summary>
    internal string Load { get; }

    /// <summary>Whether an annotation was already recorded from this opening.</summary>
    internal bool Recorded { get; private set; }

    /// <summary>Records, unless a sending of the same page is recording or has recorded, whose answer this one then shares; what wrote nothing can be sent again.</summary>
    internal Task<MarkingAnswer> RecordOnceAsync(Func<Task<MarkingAnswer>> record)
    {
        lock (turn)
        {
            if (recording is null || (recording.IsCompleted && !Recorded))
            {
                recording = RunAsync(record);
            }

            return recording;
        }
    }

    private async Task<MarkingAnswer> RunAsync(Func<Task<MarkingAnswer>> record)
    {
        var answer = await record();
        Recorded = answer.Result?.Outcome == AnnotationOutcome.Recorded;
        return answer;
    }
}
