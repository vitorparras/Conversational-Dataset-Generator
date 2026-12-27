using Core.Export;
using Core.Export.Writing;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Content.Reading;

namespace Core.Host.Releasing;

/// <summary>Checks what a request would let out by the rule the production stops by, over the bytes as they would leave.</summary>
internal static class ReleaseCheck
{
    /// <summary>How the check ended; none when what kept it from being made may pass, and it is to be made again.</summary>
    /// <param name="gathered">What was gathered of the request.</param>
    internal static ExportCheck? Of(ReleaseGathering gathered) => gathered switch
    {
        { Content: { } content } => Audited(content, gathered.Names),
        { Reason: ContentReadOutcome.NotRecorded } => null,
        _ when gathered.Refusals.Any(refusal => refusal.Kind == ExportRefusalKind.ShiftUnread) => null,
        { Refusals.Count: > 0 } or { Differences.Count: > 0 } => new ExportCheck(ExportCheckOutcome.Changed),
        _ => new ExportCheck(ExportCheckOutcome.Unread)
    };

    private static ExportCheck Audited(DatasetContent content, IReadOnlyDictionary<string, IReadOnlyCollection<string>> names)
    {
        var report = ReleaseAudit.Of(DatasetWriter.Of(content), names);
        if (report.Unchecked.Count > 0)
        {
            return new ExportCheck(ExportCheckOutcome.Unread);
        }

        return report.Blocks
            ? new ExportCheck(ExportCheckOutcome.Blocked) { Findings = [.. report.Findings.Where(finding => finding.Blocks).Select(finding => new ExportFinding(finding.Code, finding.Kind)).Distinct()] }
            : new ExportCheck(ExportCheckOutcome.Clear);
    }
}
