namespace Core.Persistence.Content.Reporting;

/// <summary>How many reports of a domain stand in each state.</summary>
/// <param name="Open">The ones to decide.</param>
/// <param name="Confirmed">The ones found to be personal data.</param>
/// <param name="Rejected">The ones found not to be.</param>
public sealed record ReportCounts(long Open, long Confirmed, long Rejected);
