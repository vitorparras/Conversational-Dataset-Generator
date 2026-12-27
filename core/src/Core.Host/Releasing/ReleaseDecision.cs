using Core.Export;
using Core.Persistence.Content.Exporting;

namespace Core.Host.Releasing;

/// <summary>A request to export held against what it would take now, which is what says whether it can be approved.</summary>
/// <param name="Request">The request, with the totals of when it was asked for.</param>
/// <param name="Now">What it would take now; none when that was not selected again or could not be.</param>
public sealed record ReleaseDecision(AskedExport Request, ReleaseView? Now)
{
    /// <summary>Whether the set is known to be another; a set with an item still to be decided has no digest to tell.</summary>
    internal bool IsChanged => Now?.Selection.Digest is { } digest && !string.Equals(digest, Request.Digest, StringComparison.Ordinal);

    /// <summary>Whether the set is the one asked for.</summary>
    internal bool IsTheSame => Now is { IsMeasured: true } && !IsChanged;

    /// <summary>Whether another person may approve it: nobody decided, its check ended, the set is the one asked for and nothing stops it.</summary>
    internal bool CanBeApproved => Request is { Standing: ExportRequestStanding.Waiting, Check: ExportCheckOutcome.Clear or ExportCheckOutcome.Blocked }
        && IsTheSame && Now!.Selection.Refusals.Count == 0;

    /// <summary>The totals of what it would take now.</summary>
    internal ExportTotals? Totals => Now is null
        ? null
        : new ExportTotals(
            Now.Selection.Items.Count,
            Now.Selection.LeftOut.Sum(reason => (long)reason.Items),
            Now.Selection.LeftOut.FirstOrDefault(reason => reason.Name == ExportItem.Emptied)?.Items ?? 0);
}
