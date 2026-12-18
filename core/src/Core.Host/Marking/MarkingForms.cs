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
    private readonly Lock turn = new();

    private readonly FormTokens<Served> loads;

    internal MarkingForms(TimeProvider time) => loads = new FormTokens<Served>(time);

    /// <summary>Keeps what the form served and gives the load that names it; the sendings of its drafts are ordered with the ones of the other forms the person has of the target.</summary>
    internal string Issue(ServedForm form)
    {
        lock (turn)
        {
            form.Read.Orders = OrdersOf(form) ?? form.Read.Orders;
            return loads.Keep(form, new Served(form, new RecordedMarkings()));
        }
    }

    /// <summary>The sendings of the drafts the person has of the target; none when no form of it is known.</summary>
    internal DraftOrders? OrdersOf(ServedForm target) => loads.AllOf(target) is { Count: > 0 } others ? others[^1].Form.Read.Orders : null;

    /// <summary>What the load served, of the target asked, when it is known, unexpired, and was served to the same person for that target in the same domain; otherwise none.</summary>
    internal ServedForm? Of(string? load, ServedForm asked) => loads.Of(load, asked) is { Form: var form } ? form with { Item = asked.Item, Batch = asked.Batch } : null;

    /// <summary>The answer the same annotation already had, or is about to have, with the load; none when it was not sent with it.</summary>
    internal Task<MarkingAnswer>? RecordedOf(string? load, ServedForm asked, AnnotationRow row, SelectedSpan? selected) => loads.Of(load, asked)?.Markings.Of(row, selected);

    /// <summary>Tells every form the person has of the target what its draft of the level given now holds of the support, so that none goes on from an older one when the draft cannot be read; what a form had
    /// sent and was not kept is in it, since each sending goes on from the one before. The form given apart, when one is, is left as it was.</summary>
    internal void DraftHolds(ServedForm target, bool whole, string? support, ReadItems? apart = null)
    {
        foreach (var read in loads.AllOf(target).Where(served => !ReferenceEquals(served.Form.Read, apart)).Select(served => served.Form.Read.Of(whole)))
        {
            (read.Unkept, read.Support) = (false, support);
        }
    }

    /// <summary>Ends the draft of the level given, as the person recorded at it: no form goes on from its support, nor any sending from what was sent of it, should the draft no
    /// longer be read. The form recorded keeps what it held, which the same form sent again is judged by.</summary>
    internal void DraftEnded(ServedForm target, bool whole, ReadItems? recorded)
    {
        DraftHolds(target, whole, support: null, recorded);
        recorded?.Of(whole).Order.End();
    }

    /// <summary>Records the annotation once for the load, however many times the same one is sent with it; a load no longer known is refused.</summary>
    internal Task<MarkingAnswer> RecordOnceAsync(string? load, ServedForm asked, AnnotationRow row, SelectedSpan? selected, Func<Task<MarkingAnswer>> record) =>
        loads.Of(load, asked) is { } served ? served.Markings.RecordOnceAsync(row, selected, record) : Task.FromResult(new MarkingAnswer(AnnotationDefect.LoadRefused, null));

    private sealed record Served(ServedForm Form, RecordedMarkings Markings);
}

/// <summary>What one load of the form served.</summary>
/// <param name="Reader">The person of the session it was served to.</param>
/// <param name="Domain">The domain of the session.</param>
/// <param name="Item">The item the form is of; none when it is of a conversation.</param>
/// <param name="Batch">The conversation the form is of, which is a batch; none when it is of an item.</param>
internal sealed record ServedForm(long Reader, int Domain, long? Item, long? Batch = null)
{
    /// <summary>The name of the cookie of the draft of the person and the item, which the screen gives; none from anywhere else.</summary>
    public string? DraftCookie { get; init; }

    /// <summary>The clearance of the text of the item when the form was opened, which a span is written with; none when there was no text to read.</summary>
    public long? Clearance { get; init; }

    /// <summary>The campaign open in the domain when the form was opened, which is the only one it records in; none with none open.</summary>
    public long? Campaign { get; init; }

    /// <summary>Whether the campaign open in the domain shows a suggestion; not with none open.</summary>
    public bool Suggests { get; init; }

    /// <summary>The suggestion shown; none when the campaign shows none or the mechanism suggested nothing.</summary>
    public Suggestion? Suggestion { get; init; }

    /// <summary>The version of the mechanism that suggested; none when nothing was suggested.</summary>
    public string? Version { get; init; }

    /// <summary>The material of the item, when the same form annotates it as a whole too; none when it does not.</summary>
    public long? Material { get; init; }

    /// <summary>The items read under the form, shared by every copy of what it served.</summary>
    public ReadItems Read { get; init; } = new();

    /// <summary>Whether the form is of the person and the domain asked, and of the item or of the material asked.</summary>
    internal bool Serves(ServedForm asked) =>
        (Reader, Domain) == (asked.Reader, asked.Domain)
        && ((Item, Batch) == (asked.Item, asked.Batch) || (asked is { Item: null, Batch: { } whole } && whole == Material));
}
