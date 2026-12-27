using Core.Persistence.Content.Campaigning;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Npgsql;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Content.Exporting;

/// <summary>The decision on a request to export: another person who curates the domain approves it or refuses it, once, with the event of the decision in the same transaction.</summary>
public sealed class ExportDecisions
{
    private readonly CampaignWriting writing;

    /// <summary>The decisions over the database.</summary>
    /// <param name="dataSource">The source of the connections, with the application's credential.</param>
    /// <param name="time">The clock on which a write that conflicted pauses before it runs again.</param>
    public ExportDecisions(NpgsqlDataSource dataSource, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentNullException.ThrowIfNull(time);
        writing = new CampaignWriting(dataSource, time);
    }

    /// <summary>Approves the request for seven days, when its check allows it and the set is still the one asked for, or says why not.</summary>
    /// <param name="act">Who approves, and in which domain.</param>
    /// <param name="requestId">The request.</param>
    /// <param name="digest">The digest of the set as it is now, selected again for this approval.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    public Task<CampaignResult> ApproveAsync(CampaignAct act, long requestId, string digest, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(act);
        ArgumentException.ThrowIfNullOrWhiteSpace(digest);
        return DecideAsync(act, requestId, (digest, null), cancellationToken);
    }

    /// <summary>Refuses the request for the reason given, whatever became of its set, or says why not.</summary>
    /// <param name="act">Who refuses, and in which domain.</param>
    /// <param name="requestId">The request.</param>
    /// <param name="reason">Why.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    public Task<CampaignResult> RefuseAsync(CampaignAct act, long requestId, ExportRefusalReason reason, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(act);
        return DecideAsync(act, requestId, (null, AskedExport.NameOf(reason)), cancellationToken);
    }

    // An approval carries the digest of the set and a refusal its reason, never both.
    private Task<CampaignResult> DecideAsync(CampaignAct act, long requestId, (string? Digest, string? Reason) decision, CancellationToken cancellationToken)
    {
        var kept = CampaignOutcome.RequestUnknown;
        return writing.RunAsync(act, WriteAsync, () => new CampaignResult(kept), cancellationToken);

        async Task<CustodyEvent?> WriteAsync(CustodyScope scope)
        {
            var asked = await AskedExport.ReadAsync(scope, requestId, cancellationToken).ConfigureAwait(false);
            if (KeptFrom(asked, act.PersonId, decision.Digest) is { } refusal)
            {
                kept = refusal;
                return null;
            }

            var approved = decision.Reason is null;
            Bound[] values =
            [
                new("domain", NpgsqlDbType.Integer, act.DomainId), new("request", NpgsqlDbType.Bigint, requestId), new("outcome", NpgsqlDbType.Text, approved ? "approved" : "refused"),
                new("reason", NpgsqlDbType.Text, decision.Reason), new("person", NpgsqlDbType.Bigint, act.PersonId)
            ];
            var reference = (string)(await ScalarAsync(scope, (ContentQueries.InsertExportDecision, values), cancellationToken).ConfigureAwait(false))!;
            return CustodyEvent.ExportDecided(act.PersonId, requestId, approved, reference);
        }
    }

    private static CampaignOutcome? KeptFrom(AskedExport? asked, long person, string? digest) => asked switch
    {
        null => CampaignOutcome.RequestUnknown,
        _ when asked.RequestedBy == person => CampaignOutcome.OwnRequest,
        { Standing: not ExportRequestStanding.Waiting } => CampaignOutcome.AlreadyDecided,
        _ when digest is null => null,
        { Check: not (ExportCheckOutcome.Clear or ExportCheckOutcome.Blocked) } => CampaignOutcome.CheckForbids,
        _ => string.Equals(asked.Digest, digest, StringComparison.Ordinal) ? null : CampaignOutcome.Changed,
    };
}
