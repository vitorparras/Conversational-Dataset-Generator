using Core.Persistence.Content.Campaigning;
using Core.Persistence.Custody;
using Npgsql;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Content.Exporting;

/// <summary>The release of what the audit found in the files of an export: who approved it releases one finding at a time, with the event in the same transaction.</summary>
public sealed class ExportReleases
{
    private readonly NpgsqlDataSource dataSource;
    private readonly CampaignWriting writing;

    /// <summary>The releases over the database.</summary>
    /// <param name="dataSource">The source of the connections, with the application's credential.</param>
    /// <param name="time">The clock on which a write that conflicted pauses before it runs again.</param>
    public ExportReleases(NpgsqlDataSource dataSource, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentNullException.ThrowIfNull(time);
        this.dataSource = dataSource;
        writing = new CampaignWriting(dataSource, time);
    }

    /// <summary>What the request was last stopped by, in the name of who reads; nothing to who does not curate the domain.</summary>
    /// <param name="act">Who reads, and in which domain.</param>
    /// <param name="requestId">The request.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<KeptFindings> FindingsAsync(CampaignAct act, long requestId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(act);
        Bound request = new("request", NpgsqlDbType.Bigint, requestId);
        return await ExportListing.InDomainAsync(
            dataSource,
            ContentActor.Person(act.PersonId),
            act.DomainId,
            async scope => new KeptFindings(
                await RowsAsync(scope, ContentQueries.ReadExportFindings, [request], FindingOf, cancellationToken).ConfigureAwait(false),
                await ScalarAsync(scope, (ContentQueries.ReadExportReleaser, [request, new("person", NpgsqlDbType.Bigint, act.PersonId)]), cancellationToken).ConfigureAwait(false) is not null),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Releases the finding for the files it was found in, while the approval holds, or says why not.</summary>
    /// <param name="act">Who releases it, and in which domain.</param>
    /// <param name="requestId">The request.</param>
    /// <param name="findingId">The finding.</param>
    /// <param name="reason">Why.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    public Task<CampaignResult> ReleaseAsync(CampaignAct act, long requestId, long findingId, ExportReleaseReason reason, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(act);
        Bound[] values =
        [
            new("id", NpgsqlDbType.Bigint, findingId), new("request", NpgsqlDbType.Bigint, requestId), new("person", NpgsqlDbType.Bigint, act.PersonId), new("reason", NpgsqlDbType.Text, NameOf(reason))
        ];
        return writing.RunAsync(
            act,
            async scope => await ScalarAsync(scope, (ContentQueries.CloseExportFinding, values), cancellationToken).ConfigureAwait(false) is string reference
                ? CustodyEvent.ExportReleased(act.PersonId, requestId, reference)
                : null,
            () => new CampaignResult(CampaignOutcome.FindingUnknown),
            cancellationToken);
    }

    private static KeptFinding FindingOf(NpgsqlDataReader row) => new(
        row.GetInt64(0),
        row.IsDBNull(1) ? null : row.GetInt64(1),
        new FoundStretch(row.GetString(2), row.GetInt32(3), row.GetInt32(4), row.GetInt32(5), row.GetInt32(6), ExportChecks.KindOf(row.GetString(7))) { Code = row.IsDBNull(8) ? null : row.GetString(8) },
        row.GetBoolean(9));

    /// <summary>The name the database keeps for the reason; it accepts no other.</summary>
    internal static string NameOf(ExportReleaseReason reason) => reason switch
    {
        ExportReleaseReason.ProtocolNumber => "protocol_number",
        ExportReleaseReason.Amount => "amount",
        ExportReleaseReason.InventedExample => "invented_example",
        ExportReleaseReason.Other => "other",
        _ => throw new ArgumentOutOfRangeException(nameof(reason)),
    };
}
