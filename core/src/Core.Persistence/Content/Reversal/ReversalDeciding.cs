using System.Diagnostics;
using Core.Ingestion.Contracts.Reversal;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Domains;
using Npgsql;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Content.Reversal;

/// <summary>The decision on a request of the domain: an authorization until the moment given, or, with none, a decline.</summary>
internal sealed class ReversalDeciding
{
    private readonly NpgsqlDataSource dataSource;
    private readonly TimeProvider time;

    internal ReversalDeciding(NpgsqlDataSource dataSource, TimeProvider time)
    {
        (this.dataSource, this.time) = (dataSource, time);
    }

    internal Task<ReversalResult> DecideAsync(ReversalAct act, DateTimeOffset? until, CancellationToken cancellationToken) =>
        ReversalAttempts.RetriedAsync(dataSource, scope => DecideInAsync(scope, act, until, cancellationToken), time, cancellationToken);

    private static async Task<(ReversalResult, CustodyEvent?)> WriteAsync(CustodyScope scope, ReversalAct act, DateTimeOffset? until, CancellationToken cancellationToken)
    {
        if (until is null)
        {
            return (new ReversalResult(ReversalOutcome.Recorded) { Id = act.RequestId }, CustodyEvent.ReversalDeclined(act.PersonId, act.RequestId));
        }

        Bound[] row =
        [
            new("domain", NpgsqlDbType.Integer, act.DomainId), new("request", NpgsqlDbType.Bigint, act.RequestId), new("person", NpgsqlDbType.Bigint, act.PersonId),
            new("until", NpgsqlDbType.TimestampTz, until.Value.ToUniversalTime()),
        ];
        var id = (long)(await ScalarAsync(scope, (ContentQueries.InsertReversalAuthorization, row), cancellationToken).ConfigureAwait(false))!;
        return (new ReversalResult(ReversalOutcome.Recorded) { Id = id }, CustodyEvent.ReversalAuthorized(act.PersonId, id, act.RequestId));
    }

    private static async Task<(ReversalResult, CustodyEvent?)> DecideInAsync(CustodyScope scope, ReversalAct act, DateTimeOffset? until, CancellationToken cancellationToken)
    {
        await ContentTransaction.DeclareInScopeAsync(scope, ContentActor.Person(act.PersonId), act.DomainId, cancellationToken).ConfigureAwait(false);
        var now = await ReversalStanding.NowAsync(scope, cancellationToken).ConfigureAwait(false);
        var isCuration = await DomainFunction.IsCurationAsync(scope, act.PersonId, act.DomainId, cancellationToken).ConfigureAwait(false);
        if (await ReversalStanding.ReadAsync(scope, act.RequestId, cancellationToken).ConfigureAwait(false) is not { } request)
        {
            // Whoever holds no grant of the domain is shown no request by the database; the refusal stays the one of the function, recorded, as before the database checked.
            return isCuration
                ? (new ReversalResult(ReversalOutcome.NotFound), null)
                : (new ReversalResult(ReversalOutcome.NotCuration), CustodyEvent.ReversalAuthorizationRefused(act.PersonId, act.RequestId, CustodyReason.ReversalFunction));
        }

        var ask = new ReversalAuthorizationAsk
        {
            RequestedBy = request.RequestedBy,
            AuthorizedBy = act.PersonId,
            AuthorizerIsCuration = isCuration,
            ValidUntil = until,
            TermDays = request.TermDays,
            Now = now,
        };
        return await AnswerAsync(scope, act, ReversalAuthorizationRule.Judge(ask), until, request.State, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>What the verdict becomes: a refusal recorded, a term refused with nothing written, a request already closed, or the authorization written.</summary>
    private static async Task<(ReversalResult, CustodyEvent?)> AnswerAsync(
        CustodyScope scope, ReversalAct act, ReversalAuthorizationVerdict verdict, DateTimeOffset? until, ReversalState state, CancellationToken cancellationToken)
    {
        return verdict switch
        {
            ReversalAuthorizationVerdict.NotCuration => Refused(ReversalOutcome.NotCuration, CustodyReason.ReversalFunction),
            ReversalAuthorizationVerdict.OwnRequest => Refused(ReversalOutcome.OwnRequest, CustodyReason.ReversalSelf),
            ReversalAuthorizationVerdict.TermInThePast => (new ReversalResult(ReversalOutcome.TermInThePast), null),
            ReversalAuthorizationVerdict.LongerThanAsked => (new ReversalResult(ReversalOutcome.LongerThanAsked), null),
            ReversalAuthorizationVerdict.Authorized when state is ReversalState.Declined or ReversalState.Authorized or ReversalState.Revealed =>
                (new ReversalResult(ReversalOutcome.Closed), null),
            ReversalAuthorizationVerdict.Authorized => await WriteAsync(scope, act, until, cancellationToken).ConfigureAwait(false),
            _ => throw new UnreachableException(),
        };

        (ReversalResult, CustodyEvent?) Refused(ReversalOutcome outcome, CustodyReason reason) =>
            (new ReversalResult(outcome), CustodyEvent.ReversalAuthorizationRefused(act.PersonId, act.RequestId, reason));
    }
}
