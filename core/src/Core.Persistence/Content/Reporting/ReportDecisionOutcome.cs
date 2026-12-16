namespace Core.Persistence.Content.Reporting;

/// <summary>What became of a decision on a report.</summary>
public enum ReportDecisionOutcome
{
    /// <summary>The report is closed, with its event.</summary>
    Decided,

    /// <summary>The domain holds no such report, or the person does not curate it, and nothing was written.</summary>
    NotFound,

    /// <summary>The report had been decided before, and that decision stays.</summary>
    AlreadyDecided,

    /// <summary>The chain did not take the event, and nothing was written.</summary>
    NotRecorded,
}
