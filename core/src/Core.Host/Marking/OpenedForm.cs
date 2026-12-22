using Core.Persistence.Content;

namespace Core.Host.Marking;

/// <summary>One opening of the form on the screen, which records at most one annotation however many times its page is sent.</summary>
internal sealed class OpenedForm
{
    private readonly Lock turn = new();

    private Task<MarkingAnswer>? recording;

    internal OpenedForm(string load) => Load = load;

    /// <summary>The load of the form, which never leaves the server.</summary>
    internal string Load { get; }

    /// <summary>Whether an annotation was already recorded from this opening.</summary>
    internal bool Recorded => RecordedWhole is not null;

    /// <summary>Whether the annotation recorded from this opening is of the whole material, and not of the item; none while none was recorded.</summary>
    internal bool? RecordedWhole { get; private set; }

    /// <summary>What the page sent with the recording under way or done, by which another sending tells whether the annotation recorded is its own.</summary>
    internal string? Content { get; private set; }

    /// <summary>Records, unless a sending of the same page is recording or has recorded, whose answer this one then shares, whatever it sent; what wrote nothing or failed can be
    /// sent again, and is never the answer of a sending of another content.</summary>
    internal async Task<MarkingAnswer> RecordOnceAsync(string content, Func<Task<MarkingAnswer>> record)
    {
        while (true)
        {
            string? sent;
            Task<MarkingAnswer> sending;
            lock (turn)
            {
                if (recording is null || (recording.IsCompleted && !Recorded))
                {
                    (Content, recording) = (content, RunAsync(record));
                }

                (sent, sending) = (Content, recording);
            }

            await ((Task)sending).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            if (sent == content || (sending.IsCompletedSuccessfully && IsRecorded(await sending)))
            {
                return await sending;
            }
        }
    }

    /// <summary>Whether an annotation was recorded from this opening, the one under way included, which the database may hold already.</summary>
    internal async Task<bool> HasRecordedAsync()
    {
        Task? sending;
        lock (turn)
        {
            sending = recording;
        }

        await (sending ?? Task.CompletedTask).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        return Recorded;
    }

    private async Task<MarkingAnswer> RunAsync(Func<Task<MarkingAnswer>> record)
    {
        var answer = await record();
        RecordedWhole = IsRecorded(answer) ? answer.Row?.BatchId is not null : null;
        return answer;
    }

    private static bool IsRecorded(MarkingAnswer answer) => answer.Result?.Outcome == AnnotationOutcome.Recorded;
}
