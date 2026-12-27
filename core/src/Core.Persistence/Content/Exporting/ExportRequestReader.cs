using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Reading;
using Core.Persistence.Content.Sealing;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Npgsql;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Content.Exporting;

/// <summary>Reads a request to export: where it stands, for who decides and for who produces, and who receives it, opened only after the chain recorded who read.</summary>
public sealed class ExportRequestReader
{
    private readonly NpgsqlDataSource dataSource;
    private readonly ProtectedContent protectedContent;
    private readonly CustodyChain chain;

    /// <summary>The reader over the database, the sealing of the installation and the chain.</summary>
    /// <param name="dataSource">The source of the connections, with the application's credential.</param>
    /// <param name="protectedContent">Opens the recipient and the contract.</param>
    /// <param name="chain">Records the reading before they are opened.</param>
    public ExportRequestReader(NpgsqlDataSource dataSource, ProtectedContent protectedContent, CustodyChain chain)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentNullException.ThrowIfNull(protectedContent);
        ArgumentNullException.ThrowIfNull(chain);
        (this.dataSource, this.protectedContent, this.chain) = (dataSource, protectedContent, chain);
    }

    /// <summary>The request as it stands now; none when the domain holds no such request or who reads does not curate it.</summary>
    /// <param name="actor">Who reads: a person, or the system when it produces.</param>
    /// <param name="domainId">The domain.</param>
    /// <param name="requestId">The request.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public Task<AskedExport?> ReadAsync(ContentActor actor, int domainId, long requestId, CancellationToken cancellationToken) =>
        ExportListing.InDomainAsync(dataSource, actor, domainId, scope => AskedExport.ReadAsync(scope, requestId, cancellationToken), cancellationToken);

    /// <summary>Who receives the export and its contract, with one event for both; with the chain broken, nothing is opened.</summary>
    /// <param name="act">Who reads, and in which domain.</param>
    /// <param name="requestId">The request.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<ExportParties> PartiesAsync(CampaignAct act, long requestId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(act);
        var stored = await ExportListing.InDomainAsync(
            dataSource,
            ContentActor.Person(act.PersonId),
            act.DomainId,
            scope => RowsAsync(
                scope,
                ContentQueries.ReadExportParties,
                [new("id", NpgsqlDbType.Bigint, requestId)],
                row => (Recipient: row.GetFieldValue<byte[]>(0), Contract: row.GetFieldValue<byte[]>(1), Key: new ContentKey(row.GetInt32(2), row.GetFieldValue<byte[]>(3))),
                cancellationToken),
            cancellationToken).ConfigureAwait(false);
        if (stored is not [var (recipient, contract, key)])
        {
            return new ExportParties(ContentReadOutcome.NotFound);
        }

        // The two were sealed together, under the same label.
        if (await SealedValueRefusal.OfAsync(dataSource, protectedContent, recipient, key, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return new ExportParties(refused.Outcome);
        }

        var reading = CustodyEvent.Of(
            CustodyAuthor.Person(act.PersonId), new CustodyItem(CustodyItemKind.ExportRequest, requestId), CustodyStep.ExportRequestRead, CustodyReason.AdministrativeAct);
        return (await chain.AppendAsync(reading, cancellationToken).ConfigureAwait(false)).Outcome == CustodyOutcome.Appended
            ? new ExportParties(
                ContentReadOutcome.Read,
                protectedContent.Open(ContentColumns.ExportRecipient, act.DomainId, recipient, key),
                protectedContent.Open(ContentColumns.ExportContract, act.DomainId, contract, key))
            : new ExportParties(ContentReadOutcome.NotRecorded);
    }
}
