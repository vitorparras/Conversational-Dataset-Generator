namespace Core.Persistence.Content.Reporting;

/// <summary>What became of the decision on the open reports of an item.</summary>
public enum ItemDecisionOutcome
{
    /// <summary>Every report is closed, with its event, and the spans confirmed are replaced.</summary>
    Decided,

    /// <summary>The person does not curate the domain, and nothing was written.</summary>
    NotCuration,

    /// <summary>The open reports of the item are not the ones decided, or its text is not the one reported any more, and nothing was written.</summary>
    Changed,

    /// <summary>The text of the item does not open, and nothing was written.</summary>
    TextUnavailable,

    /// <summary>The chain did not take the events, and nothing was written.</summary>
    NotRecorded,
}
