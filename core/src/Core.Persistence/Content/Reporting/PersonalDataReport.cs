namespace Core.Persistence.Content.Reporting;

/// <summary>A report of personal data as the queue holds it: where the span is and why it was reported, never a word of it.</summary>
/// <param name="Id">The number of the report.</param>
/// <param name="ItemId">The item of the span.</param>
/// <param name="Start">Where the span begins in the text of the item, in code points.</param>
/// <param name="End">Where the span ends, exclusive.</param>
/// <param name="Motive">Why it was reported.</param>
/// <param name="ReportedAt">When it was reported.</param>
/// <param name="State">Where it stands.</param>
public sealed record PersonalDataReport(long Id, long ItemId, int Start, int End, ReportMotive Motive, DateTimeOffset ReportedAt, ReportState State)
{
    /// <summary>Who made it, who does not decide it.</summary>
    public long ReportedBy { get; init; }

    /// <summary>Who decided it, by name; none while it is open.</summary>
    public string? DecidedBy { get; init; }

    /// <summary>When it was decided; none while it is open.</summary>
    public DateTimeOffset? DecidedAt { get; init; }

    /// <summary>Whether the text of the item is still the one the span was marked on, so that the limits say the same words.</summary>
    public bool SameText { get; init; }
}
