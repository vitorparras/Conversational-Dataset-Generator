using Core.Ingestion.Contracts.Reversal;
using Core.Persistence.Content.Sealing;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Domains;
using Npgsql;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Content.Reversal;

/// <summary>
/// The requests to reverse a marker and their authorizations (issues 103 and 104): each act is a row of its own with its event in one serializable transaction, a refusal is an event
/// and no row, an incomplete request writes nothing, and with the chain broken nothing is written, not even the refusal. Why a request asks and what for go sealed in its row.
/// </summary>
public sealed class ReversalRequests
{
    private readonly NpgsqlDataSource dataSource;
    private readonly ProtectedContent protectedContent;
    private readonly TimeProvider time;
    private readonly ReversalDeciding deciding;

    /// <summary>The requests over the database, sealed through the protected content, at the moments the clock gives.</summary>
    /// <param name="dataSource">The source of the connections, with the application's credential.</param>
    /// <param name="protectedContent">Seals why a request asks and what for.</param>
    /// <param name="time">The clock on which an act that conflicted pauses before it runs again; whether an authorization is in force is the database's to say.</param>
    public ReversalRequests(NpgsqlDataSource dataSource, ProtectedContent protectedContent, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentNullException.ThrowIfNull(protectedContent);
        ArgumentNullException.ThrowIfNull(time);
        (this.dataSource, this.protectedContent, this.time, deciding) = (dataSource, protectedContent, time, new ReversalDeciding(dataSource, time));
    }

    /// <summary>Asks for the reversal of one marker in one item: written with its event, or refused with an event of its own, or, when incomplete, nothing.</summary>
    /// <param name="domainId">The domain of the item.</param>
    /// <param name="personId">Who asks.</param>
    /// <param name="draft">What the form sent.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    public Task<ReversalResult> AskAsync(int domainId, long personId, ReversalRequestDraft draft, CancellationToken cancellationToken) =>
        AskByAsync((domainId, personId), draft, cancellationToken);

    /// <summary>Authorizes the request until the moment given, by another person of the curation, once any authorization before expired and never once declined.</summary>
    /// <param name="act">Who authorizes which request of which domain.</param>
    /// <param name="validUntil">Until when the authorization holds.</param>
    /// <param name="cancellationToken">Cancels the authorization.</param>
    public Task<ReversalResult> AuthorizeAsync(ReversalAct act, DateTimeOffset validUntil, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(act);
        return deciding.DecideAsync(act, validUntil, cancellationToken);
    }

    /// <summary>Declines the request, by another person of the curation, unless it was declined or holds an authorization in force.</summary>
    /// <param name="act">Who declines which request of which domain.</param>
    /// <param name="cancellationToken">Cancels the decline.</param>
    public Task<ReversalResult> DeclineAsync(ReversalAct act, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(act);
        return deciding.DecideAsync(act, null, cancellationToken);
    }

    // The asking for the reversal of one marker in one item: refused by scope, by function or by the markers of the item, each with its event, or sealed and written.
    private Task<ReversalResult> AskByAsync((int Domain, long Person) by, ReversalRequestDraft draft, CancellationToken cancellationToken)
    {
        var judged = ReversalRequestRule.Judge(draft);
        return judged.Verdict == ReversalRequestVerdict.Incomplete
            ? Task.FromResult(new ReversalResult(ReversalOutcome.Incomplete) { Missing = judged.Missing })
            : ReversalAttempts.RetriedAsync(dataSource, scope => AskInAsync(scope, by.Domain, by.Person, judged, cancellationToken), time, cancellationToken);
    }

    private async Task<(ReversalResult, CustodyEvent?)> AskInAsync(CustodyScope scope, int domain, long person, ReversalRequestJudgment judged, CancellationToken cancellationToken)
    {
        await ContentTransaction.DeclareInScopeAsync(scope, ContentActor.Person(person), domain, cancellationToken).ConfigureAwait(false);
        if (judged.Request is not { } request)
        {
            var wide = judged.Scope!.Value;
            return (new ReversalResult(ReversalOutcome.TooWide) { Scope = wide }, CustodyEvent.ReversalRequestRefusedByScope(person, domain, wide));
        }

        if (!await DomainFunction.IsCurationAsync(scope, person, domain, cancellationToken).ConfigureAwait(false))
        {
            return (new ReversalResult(ReversalOutcome.NotCuration), CustodyEvent.ReversalRequestRefused(person, request.ItemId, request.Marker, CustodyReason.ReversalFunction));
        }

        Bound[] marker = [new("item", NpgsqlDbType.Bigint, request.ItemId), new("marker", NpgsqlDbType.Text, request.Marker)];
        if (await ScalarAsync(scope, (ContentQueries.ReadReversalMarkerInItem, marker), cancellationToken).ConfigureAwait(false) is null)
        {
            return (new ReversalResult(ReversalOutcome.MarkerNotInItem), CustodyEvent.ReversalRequestRefused(person, request.ItemId, request.Marker, CustodyReason.ReversalScope));
        }

        var id = await InsertAsync(scope, domain, person, request, cancellationToken).ConfigureAwait(false);
        return (new ReversalResult(ReversalOutcome.Recorded) { Id = id }, CustodyEvent.ReversalRequested(person, id, request.Marker));
    }

    private async Task<long> InsertAsync(CustodyScope scope, int domain, long person, ReversalRequest request, CancellationToken cancellationToken)
    {
        using var sealing = protectedContent.Begin(ContentColumns.ReversalRequestKey, domain);
        var justification = sealing.Seal(ContentColumns.ReversalRequestText, ReversalStanding.Sealable(request));
        Bound[] row =
        [
            new("domain", NpgsqlDbType.Integer, domain), new("item", NpgsqlDbType.Bigint, request.ItemId), new("marker", NpgsqlDbType.Text, request.Marker),
            new("person", NpgsqlDbType.Bigint, person), new("term", NpgsqlDbType.Integer, request.TermDays),
            new("justification", NpgsqlDbType.Bytea, justification.Envelope.ToArray()), new("epoch", NpgsqlDbType.Integer, sealing.Stored.Epoch),
            new("wrapped", NpgsqlDbType.Bytea, sealing.Stored.Wrapped.ToArray()),
        ];
        return (long)(await ScalarAsync(scope, (ContentQueries.InsertReversalRequest, row), cancellationToken).ConfigureAwait(false))!;
    }
}
