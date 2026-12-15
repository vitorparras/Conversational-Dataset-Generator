namespace Core.Persistence.Content.Reporting;

/// <summary>Where a report stands: open until who curates the domain decides it, once.</summary>
public enum ReportState
{
    /// <summary>Nobody decided it yet.</summary>
    Open,

    /// <summary>It is personal data.</summary>
    Confirmed,

    /// <summary>It is not, and the text stays as it is.</summary>
    Rejected,
}
