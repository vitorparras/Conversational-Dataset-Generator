using System.Diagnostics;
using System.Text.Json;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Sealing;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Npgsql;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Content.Exporting;

/// <summary>The requests to export: who curates the domain asks, and the recipient and the contract are kept sealed, with the event of the request in the same transaction.</summary>
public sealed class ExportRequests
{
    private readonly ProtectedContent protectedContent;
    private readonly CampaignWriting writing;

    /// <summary>The requests over the database, sealed through the protected content.</summary>
    /// <param name="dataSource">The source of the connections, with the application's credential.</param>
    /// <param name="protectedContent">Seals the recipient and the contract with the key of their row.</param>
    /// <param name="time">The clock on which a write that conflicted pauses before it runs again.</param>
    public ExportRequests(NpgsqlDataSource dataSource, ProtectedContent protectedContent, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentNullException.ThrowIfNull(protectedContent);
        ArgumentNullException.ThrowIfNull(time);
        this.protectedContent = protectedContent;
        writing = new CampaignWriting(dataSource, time);
    }

    /// <summary>Keeps the request while the person curates the domain and the campaign is closed in it, or says why not.</summary>
    /// <param name="act">Who asks, and in which domain.</param>
    /// <param name="draft">What is asked.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    public Task<CampaignResult> AskAsync(CampaignAct act, ExportRequestDraft draft, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(act);
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentException.ThrowIfNullOrWhiteSpace(draft.Recipient);
        ArgumentException.ThrowIfNullOrWhiteSpace(draft.Contract);
        var values = Sealed(act, draft);
        return writing.RunAsync(act, WriteAsync, () => throw new UnreachableException("A request kept has its event."), cancellationToken);

        async Task<CustodyEvent?> WriteAsync(CustodyScope scope)
        {
            var request = (long)(await ScalarAsync(scope, (ContentQueries.InsertExportRequest, values), cancellationToken).ConfigureAwait(false))!;
            return CustodyEvent.ExportRequested(act.PersonId, request, draft.Reference);
        }
    }

    private Bound[] Sealed(CampaignAct act, ExportRequestDraft draft)
    {
        using var sealing = protectedContent.Begin(ContentColumns.ExportRequestKey, act.DomainId);
        return
        [
            new("domain", NpgsqlDbType.Integer, act.DomainId), new("person", NpgsqlDbType.Bigint, act.PersonId), new("campaign", NpgsqlDbType.Bigint, draft.Campaign),
            new("condition", NpgsqlDbType.Text, draft.Condition), new("leaves_out", NpgsqlDbType.Boolean, draft.LeavesOut),
            new("digest", NpgsqlDbType.Text, draft.Digest), new("counts", NpgsqlDbType.Text, JsonSerializer.Serialize(draft.Counts, JsonSerializerOptions.Web)),
            new("recipient", NpgsqlDbType.Bytea, sealing.Seal(ContentColumns.ExportRecipient, draft.Recipient).Envelope.ToArray()),
            new("contract", NpgsqlDbType.Bytea, sealing.Seal(ContentColumns.ExportContract, draft.Contract).Envelope.ToArray()),
            new("epoch", NpgsqlDbType.Integer, sealing.Stored.Epoch), new("wrapped", NpgsqlDbType.Bytea, sealing.Stored.Wrapped.ToArray())
        ];
    }
}
