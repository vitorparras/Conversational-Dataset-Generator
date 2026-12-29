using Core.Persistence.Content.Campaigning;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Custody.Verification;
using Npgsql;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Content.Exporting;

/// <summary>The delivery of an export: who asked for it takes it once, with the event in the same transaction, before the files leave.</summary>
public sealed class ExportDeliveries
{
    private readonly NpgsqlDataSource dataSource;
    private readonly CustodyVerifier verifier;
    private readonly CampaignWriting writing;

    /// <summary>The deliveries over the database.</summary>
    /// <param name="dataSource">The source of the connections, with the application's credential.</param>
    /// <param name="verifier">What verifies the chain before a delivery.</param>
    /// <param name="time">The clock on which a write that conflicted pauses before it runs again.</param>
    public ExportDeliveries(NpgsqlDataSource dataSource, CustodyVerifier verifier, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentNullException.ThrowIfNull(verifier);
        ArgumentNullException.ThrowIfNull(time);
        this.dataSource = dataSource;
        this.verifier = verifier;
        writing = new CampaignWriting(dataSource, time);
    }

    /// <summary>The delivery of the request; none while it was not made or when who reads does not curate the domain.</summary>
    /// <param name="act">Who reads, and in which domain.</param>
    /// <param name="requestId">The request.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<ExportDeliveryStanding?> OfAsync(CampaignAct act, long requestId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(act);
        var found = await ExportListing.InDomainAsync(
            dataSource,
            ContentActor.Person(act.PersonId),
            act.DomainId,
            scope => RowsAsync(
                scope,
                ContentQueries.ReadExportDelivery,
                [new("request", NpgsqlDbType.Bigint, requestId)],
                row => new ExportDeliveryStanding(row.GetString(0), row.GetFieldValue<DateTimeOffset>(1), row.GetString(2), row.GetString(3)),
                cancellationToken),
            cancellationToken).ConfigureAwait(false);
        return found.SingleOrDefault();
    }

    /// <summary>Records the delivery, or says why it may not be made. The files leave only after it is done.</summary>
    /// <param name="act">Who takes it, and in which domain.</param>
    /// <param name="requestId">The request.</param>
    /// <param name="delivery">What is handed over.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    public async Task<CampaignResult> DeliverAsync(CampaignAct act, long requestId, ExportDelivery delivery, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(act);
        ArgumentNullException.ThrowIfNull(delivery);
        if (await verifier.VerifyAsync(cancellationToken).ConfigureAwait(false) is not { Passed: true, Blocked: false })
        {
            return new CampaignResult(CampaignOutcome.NotRecorded) { Refusal = CustodyRefusals.ChainBroken() };
        }

        var kept = CampaignOutcome.RequestUnknown;
        return await writing.RunAsync(act, WriteAsync, () => new CampaignResult(kept), cancellationToken).ConfigureAwait(false);

        async Task<CustodyEvent?> WriteAsync(CustodyScope scope)
        {
            kept = CampaignOutcome.RequestUnknown;
            var found = await RowsAsync(
                scope, ContentQueries.ReadExportToDeliver, [new("request", NpgsqlDbType.Bigint, requestId)], row => (Campaign: row.GetInt64(0), Digest: row.GetString(1)), cancellationToken).ConfigureAwait(false);
            if (found is not [var asked])
            {
                return null;
            }

            // The system reads the readings of everyone, which are hidden from a person, and the person takes the export.
            await ContentTransaction.DeclareInScopeAsync(scope, ContentActor.Of(SystemWork.Assignment), act.DomainId, cancellationToken).ConfigureAwait(false);
            var facts = await ExportReading.InScopeAsync(scope, asked.Campaign, cancellationToken).ConfigureAwait(false);
            await ContentTransaction.DeclareInScopeAsync(scope, ContentActor.Person(act.PersonId), act.DomainId, cancellationToken).ConfigureAwait(false);
            if (facts is null || delivery.Selection(facts) is not { } selected || !string.Equals(selected.Digest, asked.Digest, StringComparison.Ordinal))
            {
                kept = CampaignOutcome.Changed;
                return null;
            }

            Bound[] values =
            [
                new("domain", NpgsqlDbType.Integer, act.DomainId), new("request", NpgsqlDbType.Bigint, requestId), new("person", NpgsqlDbType.Bigint, act.PersonId),
                new("mark", NpgsqlDbType.Text, delivery.Mark), new("condition", NpgsqlDbType.Text, selected.Condition),
                new("content", NpgsqlDbType.Text, delivery.Content), new("archive", NpgsqlDbType.Text, delivery.Archive)
            ];
            var reference = (string)(await ScalarAsync(scope, (ContentQueries.InsertExportDelivery, values), cancellationToken).ConfigureAwait(false))!;
            return CustodyEvent.ExportDelivered(act.PersonId, requestId, reference);
        }
    }
}
