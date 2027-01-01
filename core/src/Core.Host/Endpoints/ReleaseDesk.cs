using Core.Export;
using Core.Export.Writing;
using Core.Host.Releasing;
using Core.Ingestion.Contracts.Residue;
using Core.Persistence.Content;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Content.Reading;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Tampering;
using Core.Persistence.Custody.Verification;
using Core.Persistence.Domains;
using Core.Persistence.People;
using Core.Platform.Keys;
using Npgsql;

namespace Core.Host.Endpoints;

/// <summary>What the screens of the export ask of the server, each request recomputed whole and sealed with the master key read at that moment.</summary>
internal sealed class ReleaseDesk
{
    private readonly IServiceProvider startup;
    private readonly NpgsqlDataSource source;
    private readonly ReleaseSelections selections;
    private readonly TimeProvider time;
    private readonly DomainListing domains;
    private readonly PersonRegistry registry;

    internal ReleaseDesk(IServiceProvider startup, NpgsqlDataSource source, ReleaseSelections selections, TimeProvider time)
    {
        this.startup = startup;
        this.source = source;
        this.selections = selections;
        this.time = time;
        domains = new DomainListing(source);
        registry = new PersonRegistry(source);
        Decisions = new ExportDecisions(source, time);
        Releases = new ExportReleases(source, time);
        Tampering = new TamperingRecords(source, time);
    }

    /// <summary>What writes the decision on a request.</summary>
    internal ExportDecisions Decisions { get; }

    /// <summary>What was found in the files of a request, and what releases it.</summary>
    internal ExportReleases Releases { get; }

    /// <summary>What keeps the domain from exporting after a tampering, and the decision on it.</summary>
    internal TamperingRecords Tampering { get; }

    /// <summary>Holds a session that asks for another export too soon.</summary>
    internal RepetitionLimit Asking { get; } = new();

    /// <summary>Holds a session that sends another export to be produced too soon, counted apart from the asking.</summary>
    internal RepetitionLimit Producing { get; } = new();

    /// <summary>The productions of the exports.</summary>
    internal required ExportRuns Runs { get; init; }

    /// <summary>What hands an export over.</summary>
    internal required ReleaseHandover Handover { get; init; }

    /// <summary>What is known of the productions of this process.</summary>
    internal required ReleaseProgress Progress { get; init; }

    /// <summary>The first event that does not hold, by the last verification of the chain; none when it passed or none was made.</summary>
    internal async Task<long?> BrokenAtAsync(CancellationToken cancellationToken) =>
        await new RecordedVerificationReader(source).LastAsync(cancellationToken).ConfigureAwait(false) is { Passed: false } last ? last.FirstInconsistent : null;

    internal Task<int?> DomainIdOfAsync(string name, CancellationToken cancellationToken) => GrantedDomains.IdOfAsync(domains, name, cancellationToken);

    internal Task<ExportPage> RequestsAsync(CampaignAct act, ExportFilter filter, int page, CancellationToken cancellationToken) =>
        ExportListing.RequestsAsync(source, act, filter, page, cancellationToken);

    internal Task<ExportPage> ToDecideAsync(CampaignAct act, CancellationToken cancellationToken) => ExportListing.ToDecideAsync(source, act, cancellationToken);

    internal Task<AskedExport?> RequestAsync(CampaignAct act, long id, CancellationToken cancellationToken) =>
        ExportListing.RequestAsync(source, ContentActor.Person(act.PersonId), act.DomainId, id, cancellationToken);

    internal Task<AskedExport?> HistoryAsync(CampaignAct act, long id, CancellationToken cancellationToken) => ExportListing.HistoryAsync(source, act, id, cancellationToken);

    /// <summary>The name of who asked, whom the request keeps on record.</summary>
    internal async Task<string> NameOfAsync(long id, CancellationToken cancellationToken) =>
        (await registry.NamesOfAsync([id], cancellationToken).ConfigureAwait(false))[id];

    /// <summary>What the request would take now, selected again as it was asked; none when its condition is not declared anymore or its campaign is not there.</summary>
    internal Task<ReleaseView?> MeasuredAsync(int domainId, AskedExport asked, CancellationToken cancellationToken) => selections.OfAsync(domainId, asked, cancellationToken);

    /// <summary>Who receives the export and its contract, with the reading in the chain; a key that cannot be read opens nothing.</summary>
    internal async Task<ExportParties> PartiesAsync(CampaignAct act, long id, CancellationToken cancellationToken)
    {
        using var reading = await startup.GetRequiredService<IMasterKeySource>().ReadAsync(cancellationToken).ConfigureAwait(false);
        if (reading.Failure is not null)
        {
            return new ExportParties(ContentReadOutcome.LabelMissing);
        }

        var content = CompositionRoot.ContentOf(reading, await RegisteredLabels.ReadAsync(source, cancellationToken).ConfigureAwait(false));
        return await CompositionRoot.ReleasePartiesOf(source, content).PartiesAsync(act, id, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// What is written where the finding is, by the files written again with no text but the one of its item, whose reading enters the chain in the name of the person before it opens; none when the
    /// set is no longer the one asked for, a key cannot be read or the audit no longer finds the same there. Outside the items no text is needed, and only a name needs the maps.
    /// </summary>
    internal async Task<ReleaseStretch> StretchAsync(CampaignAct act, AskedExport asked, KeptFinding finding, CancellationToken cancellationToken)
    {
        if (await MeasuredAsync(act.DomainId, asked, cancellationToken).ConfigureAwait(false) is not { } view || !new ReleaseDecision(asked, view).Holds)
        {
            return new ReleaseStretch(null) { IsUnapproved = true };
        }

        var ask = new ReleaseAsk(act.DomainId, asked.Campaign, new ExportRequest(asked.Condition, asked.LeavesOut), view.Selection)
        {
            KeepsTextsClosed = true,
            OpensNamesOf = code => finding.Place.Kind == ResidueKind.MapName && (finding.Place.Code ?? code) == code
        };
        ReleaseGathering gathered;
        try
        {
            gathered = await selections.GatherAsync(ask, cancellationToken).ConfigureAwait(false);
        }
        catch (CustodyChainBrokenException)
        {
            return new ReleaseStretch(null, IsNotRecorded: true);
        }

        if (gathered is not { Content: { } content, Cut: { } cut })
        {
            return new ReleaseStretch(null);
        }

        string? itsText = null;
        if (finding is { Item: { } item, Place.File: DatasetWriter.ItemsName })
        {
            using var reading = await startup.GetRequiredService<IMasterKeySource>().ReadAsync(cancellationToken).ConfigureAwait(false);
            if (reading.Failure is not null)
            {
                return new ReleaseStretch(null);
            }

            var opener = CompositionRoot.ReadingOf(source, CompositionRoot.ContentOf(reading, await RegisteredLabels.ReadAsync(source, cancellationToken).ConfigureAwait(false)));
            var opened = await opener.ReadAsync(new ContentRead(ContentActor.Person(act.PersonId), ContentColumns.PseudonymizedText, act.DomainId, item), cancellationToken).ConfigureAwait(false);
            if (opened.Text is not { } text)
            {
                return new ReleaseStretch(null, opened.Outcome == ContentReadOutcome.NotRecorded);
            }

            itsText = text;
            content = content with { Items = [.. content.Items.Select(one => one.Code == finding.Place.Code ? one with { Text = text } : one)] };
        }

        // The audit reads every field of the line of an item, and a report only says a place of its text.
        var stretch = ReleaseAudit.StretchOf(ReleaseAudit.WrittenOf(content, cut), gathered.Names, finding.Place);
        return new ReleaseStretch(stretch) { IsInText = stretch is not null && itsText is not null && ReleaseAudit.CutOf(itsText, finding.Place) == stretch };
    }

    /// <summary>The campaign of the domain that closed last, measured by what was asked; none when no campaign closed.</summary>
    internal async Task<ReleaseView?> ReadAsync(int domainId, ReleaseAsked? asked, CancellationToken cancellationToken)
    {
        var request = asked is not null && selections.Knows(asked.Condition) ? new ExportRequest(asked.Condition, asked.LeavesOut) : null;
        return await ExportListing.LastClosedAsync(source, domainId, cancellationToken).ConfigureAwait(false) is { } campaign
            ? await selections.OfAsync(domainId, campaign, request, cancellationToken).ConfigureAwait(false)
            : null;
    }

    /// <summary>Keeps the request over what was just measured; none when the key cannot be read.</summary>
    internal async Task<CampaignResult?> AskAsync(CampaignAct act, ReleaseView view, ReleaseAsked asked, CancellationToken cancellationToken)
    {
        using var reading = await startup.GetRequiredService<IMasterKeySource>().ReadAsync(cancellationToken).ConfigureAwait(false);
        if (reading.Failure is not null)
        {
            return null;
        }

        var content = CompositionRoot.ContentOf(reading, await RegisteredLabels.ReadAsync(source, cancellationToken).ConfigureAwait(false));
        var draft = new ExportRequestDraft
        {
            Campaign = view.Campaign.Id,
            Condition = asked.Condition,
            LeavesOut = asked.LeavesOut,
            Digest = view.Selection.Digest!,
            Counts = CountsOf(view.Selection),
            Recipient = asked.Recipient,
            Contract = asked.Contract
        };
        return await CompositionRoot.ReleaseRequestsOf(source, content, time).AskAsync(act, draft, cancellationToken).ConfigureAwait(false);
    }

    private static ExportRequestCounts CountsOf(ExportSelection selection) => new()
    {
        Items = selection.Items.Count,
        LeftOut = selection.LeftOut.ToDictionary(count => count.Name, count => count.Items, StringComparer.Ordinal),
        Categories = selection.Categories.ToDictionary(count => count.Name, count => count.Items, StringComparer.Ordinal),
        Floors = new Dictionary<string, decimal>(StringComparer.Ordinal)
        {
            [nameof(ExportFloors.Items)] = selection.Items.Count,
            [nameof(ExportFloors.PerCategory)] = selection.Categories.Select(category => category.Items).DefaultIfEmpty().Min(),
            [nameof(ExportFloors.Ratio)] = Math.Ceiling((selection.Ratio ?? 0) * 100) / 100
        }
    };
}
