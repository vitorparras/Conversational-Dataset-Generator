using System.Globalization;
using System.Security.Cryptography;
using Core.Export;
using Core.Export.Auditing;
using Core.Export.Writing;
using Core.Persistence.Content;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Content.Reading;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Verification;

namespace Core.Host.Releasing;

/// <summary>
/// Hands an export over to who asked for it: writes the files again, holds them against the digest of the production, gives the manifest its mark and the top of the chain, audits it whole and records
/// the delivery. Only then does the file exist for who called, and it is kept nowhere.
/// </summary>
internal sealed class ReleaseHandover
{
    /// <summary>How many marks are drawn: one in use, or that reads as a name, is as good as never drawn twice in a row.</summary>
    private const int MostDraws = 5;

    private readonly ReleaseSelections selections;
    private readonly ExportRuns runs;
    private readonly ExportDeliveries deliveries;
    private readonly ChainSealer sealer;

    internal ReleaseHandover(ReleaseSelections selections, ExportRuns runs, ExportDeliveries deliveries, ChainSealer sealer)
    {
        this.selections = selections;
        this.runs = runs;
        this.deliveries = deliveries;
        this.sealer = sealer;
    }

    /// <summary>What draws the mark of a delivery.</summary>
    internal Func<string> Draw { get; init; } = DeliveryMark.Draw;

    /// <summary>Hands the export over, or says why it may not leave. The approval, the person and a delivery made before are the database's to refuse.</summary>
    /// <param name="act">Who takes it, and in which domain.</param>
    /// <param name="asked">The request.</param>
    /// <param name="produced">The digest of the content the last production wrote.</param>
    /// <param name="cancellationToken">Cancels the handing over.</param>
    internal async Task<ReleaseHandoverResult> HandAsync(CampaignAct act, AskedExport asked, string produced, CancellationToken cancellationToken)
    {
        var view = await selections.OfAsync(act.DomainId, asked, cancellationToken).ConfigureAwait(false);
        if (RefusalOf(new ReleaseDecision(asked, view)) is { } refusal)
        {
            return new ReleaseHandoverResult(refusal);
        }

        var request = new ExportRequest(asked.Condition, asked.LeavesOut);
        ReleaseGathering gathered;
        try
        {
            gathered = await selections.GatherAsync(new ReleaseAsk(act.DomainId, asked.Campaign, request, view!.Selection), cancellationToken).ConfigureAwait(false);
        }
        catch (CustodyChainBrokenException)
        {
            return new ReleaseHandoverResult(ReleaseHandoverOutcome.NotRecorded);
        }

        if (gathered is not { Content: { } content, Cut: { } cut })
        {
            return new ReleaseHandoverResult(gathered switch
            {
                { Reason: ContentReadOutcome.NotRecorded or ContentReadOutcome.LabelMissing } => ReleaseHandoverOutcome.NotRecorded,
                { Unread: not null } => ReleaseHandoverOutcome.Stopped,
                _ => ReleaseHandoverOutcome.Changed
            });
        }

        var audited = ReleaseAudit.WrittenOf(content, cut);
        DatasetFile[] files = [.. audited.Where(file => file.Name != DatasetManifest.Name)];
        if (DatasetArchive.DigestOf(DatasetArchive.SumsOf(files)) != produced)
        {
            return new ReleaseHandoverResult(ReleaseHandoverOutcome.Outdated);
        }

        var released = await runs.ReleasedAsync(act.DomainId, asked.Id, DatasetArchive.DigestOf(DatasetArchive.SumsOf(audited)), cancellationToken).ConfigureAwait(false);
        for (var draw = 0; draw < MostDraws; draw++)
        {
            var top = await sealer.MakeAsync(cancellationToken).ConfigureAwait(false);
            var its = new DatasetDelivery(Draw(), top.Events, top.Digest);
            var manifest = DatasetManifest.Of(content, files, cut, its);
            DatasetFile[] whole = [.. files, manifest];
            var stop = StopOf(whole, ReleaseAudit.Of(whole, gathered.Names, released, ReleaseAudit.ModelsOf(content)), its);
            if (stop == ReleaseHandoverOutcome.Stopped)
            {
                return new ReleaseHandoverResult(ReleaseHandoverOutcome.Stopped);
            }

            if (stop is null)
            {
                var archive = DatasetArchive.Of(manifest, files);
                var delivery = new ExportDelivery(facts => selections.SetOf(facts, request), its.Mark, produced, Convert.ToHexStringLower(SHA256.HashData(archive)));
                var recorded = (await deliveries.DeliverAsync(act, asked.Id, delivery, cancellationToken).ConfigureAwait(false)).Outcome;
                if (recorded != CampaignOutcome.MarkTaken)
                {
                    return recorded == CampaignOutcome.Done ? new ReleaseHandoverResult(ReleaseHandoverOutcome.Done, archive) : new ReleaseHandoverResult(OutcomeOf(recorded));
                }
            }
        }

        return new ReleaseHandoverResult(ReleaseHandoverOutcome.Coincided);
    }

    /// <summary>What keeps the set from leaving as it is now; none when it is the one approved and nothing stops it.</summary>
    internal static ReleaseHandoverOutcome? RefusalOf(ReleaseDecision decision) => decision switch
    {
        { Holds: true } => null,
        { IsChanged: true } => ReleaseHandoverOutcome.Changed,
        _ => ReleaseHandoverOutcome.Impeded
    };

    /// <summary>What the audit of the files with the whole manifest leads to: another mark, when all it found is in what this delivery alone has, or the end.</summary>
    internal static ReleaseHandoverOutcome? StopOf(IReadOnlyList<DatasetFile> files, ResidueReport report, DatasetDelivery its)
    {
        if (!report.Blocks)
        {
            return null;
        }

        string[] own = [its.Mark, its.ChainSequence.ToString(CultureInfo.InvariantCulture), its.ChainDigest];
        return report.Unchecked.Count == 0 && ReleaseAudit.TextsStoppedIn(files, report).All(own.Contains) ? ReleaseHandoverOutcome.Coincided : ReleaseHandoverOutcome.Stopped;
    }

    private static ReleaseHandoverOutcome OutcomeOf(CampaignOutcome refused) => refused switch
    {
        CampaignOutcome.AlreadyDelivered => ReleaseHandoverOutcome.AlreadyTaken,
        CampaignOutcome.NotApproved => ReleaseHandoverOutcome.Ended,
        CampaignOutcome.Changed => ReleaseHandoverOutcome.Changed,
        CampaignOutcome.Outdated => ReleaseHandoverOutcome.Outdated,
        CampaignOutcome.NotRecorded => ReleaseHandoverOutcome.NotRecorded,
        _ => ReleaseHandoverOutcome.NotOfThisPerson
    };
}
