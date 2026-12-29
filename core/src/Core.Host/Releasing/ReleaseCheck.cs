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
        { Content: { } content, Cut: { } cut } => Audited(content, cut, gathered.Names),
        { Reason: ContentReadOutcome.NotRecorded } => null,
        _ when gathered.Refusals.Any(refusal => refusal.Kind == ExportRefusalKind.ShiftUnread) => null,
        _ when gathered.Differences.Count > 0 || gathered.Refusals.Any(refusal => !IsOfTheServer(refusal.Kind)) => new ExportCheck(ExportCheckOutcome.Changed),
        _ => new ExportCheck(ExportCheckOutcome.Unread)
    };

    // Kept for good, a fault of the installation told as a change of the set would name a false cause.
    private static bool IsOfTheServer(ExportRefusalKind kind) => kind is ExportRefusalKind.VersionWithoutText or ExportRefusalKind.FloorNotDeclared
        or ExportRefusalKind.ShiftNotDrawn or ExportRefusalKind.ShiftLost or ExportRefusalKind.StepWithoutACase;

    private static ExportCheck Audited(DatasetContent content, DatasetCut cut, IReadOnlyDictionary<string, IReadOnlyCollection<string>> names) =>
        ReleaseAudit.Of(ReleaseAudit.WrittenOf(content, cut), names, [], ReleaseAudit.ModelsOf(content)) switch
        {
            { Unchecked.Count: > 0 } => new ExportCheck(ExportCheckOutcome.Unread),
            { Blocks: true } report => new ExportCheck(ExportCheckOutcome.Blocked) { Findings = [.. report.Findings.Where(finding => finding.Blocks).Select(finding => new ExportFinding(finding.Code, finding.Kind)).Distinct()] },
            _ => new ExportCheck(ExportCheckOutcome.Clear)
        };
}
