namespace Core.Persistence.Content.Reporting;

/// <summary>What became of the report of one or more spans, which is recorded whole or not at all.</summary>
public enum ReportOutcome
{
    /// <summary>Every span is in the queue, each with its event; one already there, and open, counts as recorded.</summary>
    Recorded,

    /// <summary>The person does not annotate in the domain by a grant valid there any more, and nothing was written.</summary>
    WithoutGrant,

    /// <summary>One of the items is of a material the person has no item of, and nothing was written.</summary>
    ItemNotFound,

    /// <summary>The text of one of the items changed since it was shown, and nothing was written.</summary>
    TextChanged,

    /// <summary>The chain did not take an event, and nothing was written.</summary>
    NotRecorded,
}
