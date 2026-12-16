namespace Core.Persistence.Content.Reporting;

/// <summary>The spans one person reports at once, for one motive.</summary>
/// <param name="PersonId">Who reports.</param>
/// <param name="DomainId">The domain of the items.</param>
/// <param name="Spans">The spans, each with the clearance of the text it was marked on.</param>
/// <param name="Motive">Why they are reported.</param>
public sealed record ReportRequest(long PersonId, int DomainId, IReadOnlyList<AnnotationSupport> Spans, ReportMotive Motive);
