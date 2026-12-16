namespace Core.Persistence.Content.Reporting;

/// <summary>A page of the queue.</summary>
/// <param name="State">The reports in this state.</param>
/// <param name="Take">How many to bring.</param>
/// <param name="Skip">How many to skip.</param>
public sealed record ReportPage(ReportState State, int Take, int Skip);
