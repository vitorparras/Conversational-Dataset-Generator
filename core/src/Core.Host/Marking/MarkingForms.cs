using Core.Annotation;
using Core.Annotation.Suggesting;
using Core.Persistence.Content;

namespace Core.Host.Marking;

/// <summary>
/// What each load of the form of annotation served, kept in memory under a random load for a working day, up to a limit per person: the person, the domain and the item or conversation it
/// was served for, the suggestion shown and the version of its mechanism, and what was recorded from it. A load lost in a restart is unknown, and the label chosen on it is refused rather
/// than written as created by the person.
/// </summary>
internal sealed class MarkingForms
{
    private readonly FormTokens<Served> loads;

    internal MarkingForms(TimeProvider time) => loads = new FormTokens<Served>(time);

    /// <summary>Keeps what the form served and gives the load that names it.</summary>
    internal string Issue(ServedForm form) => loads.Keep(form, new Served(form, new RecordedMarkings()));

    /// <summary>What the load served, when it is known, unexpired, and was served to the same person for the same target of the same domain; otherwise none.</summary>
    internal ServedForm? Of(string? load, ServedForm asked) => loads.Of(load, asked)?.Form;

    /// <summary>Records the annotation once for the load, however many times the same one is sent with it; a load no longer known is refused.</summary>
    internal Task<MarkingAnswer> RecordOnceAsync(string? load, ServedForm asked, AnnotationRow row, Func<Task<MarkingAnswer>> record) =>
        loads.Of(load, asked) is { } served ? served.Markings.RecordOnceAsync(row, record) : Task.FromResult(new MarkingAnswer(AnnotationDefect.LoadRefused, null));

    private sealed record Served(ServedForm Form, RecordedMarkings Markings);
}

/// <summary>What one load of the form served.</summary>
/// <param name="Reader">The person of the session it was served to.</param>
/// <param name="Domain">The domain of the session.</param>
/// <param name="Item">The item the form is of; none when it is of a conversation.</param>
/// <param name="Batch">The conversation the form is of, which is a batch; none when it is of an item.</param>
internal sealed record ServedForm(long Reader, int Domain, long? Item, long? Batch = null)
{
    /// <summary>The clearance of the text of the item when the form was opened, which a span is written with; none when there was no text to read.</summary>
    public long? Clearance { get; init; }

    /// <summary>The suggestion shown; none when the mechanism suggested nothing.</summary>
    public Suggestion? Suggestion { get; init; }

    /// <summary>The version of the mechanism that suggested; none when nothing was suggested.</summary>
    public string? Version { get; init; }
}
