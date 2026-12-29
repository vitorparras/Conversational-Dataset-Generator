using Core.Export;
using Core.Export.Writing;
using Core.Ingestion.Contracts.Residue;
using Core.Persistence.Content;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Content.Reading;
using Core.Persistence.Custody;
using Npgsql;

namespace Core.Host.Releasing;

/// <summary>
/// Makes the oldest production of a domain: sends the seal, holds the chain, the seal and the approval, then the set, then the files as they would leave, and the set once more, which may have
/// changed meanwhile. It stops at the first check that fails and keeps the digest of the files, never the files. What may pass, as a broken chain or a key not read, leaves it open, to be made
/// again from the start.
/// </summary>
internal sealed class ReleaseProduction
{
    /// <summary>What stands for the digest of a set that has none, which no approval was given to.</summary>
    private const string Undecided = "undecided";

    private readonly NpgsqlDataSource source;
    private readonly ExportRuns runs;
    private readonly ReleaseSelections selections;
    private readonly SealSendingService seals;
    private readonly ReleaseProgress progress;
    private readonly ILoggerFactory loggers;

    internal ReleaseProduction(NpgsqlDataSource source, ExportRuns runs, ReleaseSelections selections, SealSendingService seals, ReleaseProgress progress, ILoggerFactory loggers)
    {
        this.source = source;
        this.runs = runs;
        this.selections = selections;
        this.seals = seals;
        this.progress = progress;
        this.loggers = loggers;
    }

    /// <summary>Makes the oldest production of the domain, and says whether it ended; none when there is none to make.</summary>
    internal async Task<bool?> StepAsync(int domainId, CancellationToken cancellationToken)
    {
        if (await runs.NextAsync(domainId, cancellationToken).ConfigureAwait(false) is not { } run)
        {
            return null;
        }

        var logger = loggers.CreateLogger<ReleaseProduction>();
        progress.Tell(run, new ReleaseProgressNote(ExportRunCheck.Chain));
        ExportRunResult? ended;
        try
        {
            ended = await TryMakeAsync(domainId, run, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception failure) when (ServingFailure.CanReport(failure))
        {
            PutOff(run);
            throw;
        }

        if (ended is not { Outcome: not ExportRunOutcome.NotRecorded })
        {
            PutOff(run);
            logger.ReleaseProductionPutOff(run.Id, domainId);
            return false;
        }

        logger.ReleaseProductionEnded(run.Id, domainId, ended.Outcome, ended.StoppedAt);
        return true;
    }

    private void PutOff(OpenExportRun run) => progress.Tell(run, (progress.Of(run.Request, run.Id) ?? new ReleaseProgressNote(ExportRunCheck.Chain)) with { IsPutOff = true });

    // Tried again for ever, a failure of the set itself would keep the production, and every one after it, with no end.
    private async Task<ExportRunResult?> TryMakeAsync(int domainId, OpenExportRun run, CancellationToken cancellationToken)
    {
        try
        {
            return await MakeAsync(domainId, run, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception failure) when (ServingFailure.CanReport(failure) && !ReleaseCheckService.MayPass(failure))
        {
            // Nothing is closed by the chain: before the first check answers, what fails is the reading of the request.
            var at = progress.Of(run.Request, run.Id) is { At: > ExportRunCheck.Chain and var reached } ? reached : ExportRunCheck.Request;
            loggers.CreateLogger<ReleaseProduction>().ReleaseProductionFailed(run.Id, domainId, failure.GetType().Name);
            return at == ExportRunCheck.Request && await runs.CheckAsync(domainId, run.Id, Undecided, cancellationToken).ConfigureAwait(false) is { StoppedAt: ExportRunCheck.Chain }
                ? null
                : await StopAsync(domainId, run, new ReleaseProgressNote(at), cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>How the production ended; none when it is to be made again.</summary>
    private async Task<ExportRunResult?> MakeAsync(int domainId, OpenExportRun run, CancellationToken cancellationToken)
    {
        var asked = await ExportListing.RequestAsync(source, ContentActor.Of(SystemWork.Assignment), domainId, run.Request, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("A production of a request that is not there.");
        var sending = await seals.SendNowAsync(cancellationToken).ConfigureAwait(false);
        if (sending == SealSending.Interrupted)
        {
            return null;
        }

        var view = await selections.OfAsync(domainId, asked, cancellationToken).ConfigureAwait(false);
        switch (await runs.CheckAsync(domainId, run.Id, view?.Selection.Digest ?? Undecided, cancellationToken).ConfigureAwait(false))
        {
            case { Outcome: ExportRunOutcome.NotOpen } closed:
                return closed;
            case { StoppedAt: ExportRunCheck.Chain }:
                return null;
            case var _ when sending is SealSending.NotDelivered or SealSending.Failed:
                return await StopAsync(domainId, run, new ReleaseProgressNote(ExportRunCheck.Seal) { IsUnsealed = sending == SealSending.NotDelivered }, cancellationToken).ConfigureAwait(false);
            case { StoppedAt: { } stop }:
                return await StopAsync(domainId, run, new ReleaseProgressNote(stop) { View = view }, cancellationToken).ConfigureAwait(false);
            default:
                return await GatherAsync(domainId, run, asked, view!, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<ExportRunResult?> GatherAsync(int domainId, OpenExportRun run, AskedExport asked, ReleaseView view, CancellationToken cancellationToken)
    {
        progress.Tell(run, new ReleaseProgressNote(ExportRunCheck.Opinion));
        if (view.Selection.Refusals.Count > 0)
        {
            return await RefuseAsync(domainId, run, view, cancellationToken).ConfigureAwait(false);
        }

        progress.Tell(run, new ReleaseProgressNote(ExportRunCheck.Residue));
        var request = new ExportRequest(asked.Condition, asked.LeavesOut);
        var gathered = await selections.GatherAsync(new ReleaseAsk(domainId, asked.Campaign, request, view.Selection), cancellationToken).ConfigureAwait(false);
        if (gathered.Reason is ContentReadOutcome.NotRecorded or ContentReadOutcome.LabelMissing)
        {
            return null;
        }

        if (gathered is { Content: null, Unread: not null })
        {
            return await StopAsync(domainId, run, new ReleaseProgressNote(ExportRunCheck.Residue), cancellationToken).ConfigureAwait(false);
        }

        if (gathered is not { Content: { } content, Cut: { } cut })
        {
            return await RefuseAsync(domainId, run, await selections.OfAsync(domainId, asked, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
        }

        // A release is of the manifest too, which the digest of the set does not cover.
        var files = ReleaseAudit.WrittenOf(content, cut);
        var audited = DatasetArchive.DigestOf(DatasetArchive.SumsOf(files));
        var released = await runs.ReleasedAsync(domainId, run.Request, audited, cancellationToken).ConfigureAwait(false);
        var report = ReleaseAudit.Of(files, gathered.Names, released, ReleaseAudit.ModelsOf(content));
        ResidueKind[] warnings = [.. report.Findings.Select(finding => finding.Kind).Where(kind => !BlockingResidue.Kinds.Contains(kind)).Distinct().Order()];
        if (report.Blocks)
        {
            progress.Tell(run, new ReleaseProgressNote(ExportRunCheck.Residue) { Warnings = warnings, Unchecked = report.Unchecked.Count, Unanswered = content.Items.Count });
            return await runs.BlockByResidueAsync(domainId, run.Id, audited, ReleaseAudit.StoppingOf(files, report), selections.Versions, cancellationToken).ConfigureAwait(false);
        }

        progress.Tell(run, new ReleaseProgressNote(ExportRunCheck.Cases) { Warnings = warnings, Unanswered = content.Items.Count });

        // The texts were read in one moment: an item emptied after it is still in the files.
        var later = await selections.OfAsync(domainId, asked, cancellationToken).ConfigureAwait(false);
        if (later is not { Selection.Refusals.Count: 0 } || later.Selection.Digest != asked.Digest)
        {
            return await RefuseAsync(domainId, run, later, cancellationToken).ConfigureAwait(false);
        }

        var digest = DatasetArchive.DigestOf(DatasetArchive.SumsOf(files.Where(file => file.Name != DatasetManifest.Name)));
        var digests = new ExportRunDigests(facts => selections.DigestOf(facts, request), digest);
        var made = await runs.ProduceAsync(domainId, run.Id, digests, selections.Versions, cancellationToken).ConfigureAwait(false);
        if (made.StoppedAt is { } stop)
        {
            progress.Tell(run, new ReleaseProgressNote(stop) { View = await selections.OfAsync(domainId, asked, cancellationToken).ConfigureAwait(false) });
        }

        return made;
    }

    // A set that is no longer the one approved stops at the approval, whatever else refuses it.
    private async Task<ExportRunResult?> RefuseAsync(int domainId, OpenExportRun run, ReleaseView? view, CancellationToken cancellationToken)
    {
        var digest = view?.Selection.Digest ?? Undecided;
        var held = await runs.CheckAsync(domainId, run.Id, digest, cancellationToken).ConfigureAwait(false);
        return (held, ReleaseProductionChecks.First(view?.Selection.Refusals ?? [])) switch
        {
            ({ Outcome: ExportRunOutcome.NotOpen }, _) => held,
            ({ StoppedAt: ExportRunCheck.Chain }, _) => null,
            ({ StoppedAt: { } stop }, _) => await StopAsync(domainId, run, new ReleaseProgressNote(stop) { View = view }, cancellationToken).ConfigureAwait(false),
            (_, { } first and not ExportRefusalKind.ShiftUnread) =>
                await StopAsync(domainId, run, new ReleaseProgressNote(ReleaseProductionChecks.Of(first)) { View = view }, cancellationToken).ConfigureAwait(false),
            _ => null
        };
    }

    private Task<ExportRunResult> StopAsync(int domainId, OpenExportRun run, ReleaseProgressNote note, CancellationToken cancellationToken)
    {
        progress.Tell(run, note);
        return runs.BlockAsync(domainId, run.Id, note.At, selections.Versions, cancellationToken);
    }
}
