using Core.Persistence.Content.Reading;
using Core.Persistence.Content.Sealing;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Custody.Chain.Append;
using Core.Persistence.Domains;
using Core.Platform.Keys;
using Npgsql;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Content.Criteria;

/// <summary>The record of the decisions of criterion of a domain: it only grows, its texts are sealed, and what was in force at any moment is read from it.</summary>
public sealed class CriterionDecisions
{
    private const int EpochColumn = 5;
    private const int WrappedColumn = 6;
    private const int ReplacesColumn = 7;
    private const int ReplacedByColumn = 9;

    private readonly NpgsqlDataSource dataSource;
    private readonly ProtectedContent protectedContent;

    /// <summary>The decisions over the database, sealed and opened through the protected content.</summary>
    /// <param name="dataSource">The source of the connections, with the application's credential.</param>
    /// <param name="protectedContent">Seals and opens the texts with the key of their row.</param>
    public CriterionDecisions(NpgsqlDataSource dataSource, ProtectedContent protectedContent)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentNullException.ThrowIfNull(protectedContent);
        (this.dataSource, this.protectedContent) = (dataSource, protectedContent);
    }

    /// <summary>Records the decision of the person in the domain, in force from now on, or says why not.</summary>
    /// <param name="domainId">The domain the decision is for.</param>
    /// <param name="personId">Who decides.</param>
    /// <param name="draft">What was typed.</param>
    /// <param name="cancellationToken">Cancels the recording.</param>
    /// <exception cref="CustodyChainBrokenException">The chain is broken, and no content is written.</exception>
    public Task<CriterionOutcome> RecordAsync(int domainId, long personId, CriterionDraft draft, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        return draft.IsComplete
            ? FreeTextConfirmation.WritingAsync(() => RecordCompleteAsync(domainId, personId, draft, cancellationToken), cancellationToken)
            : Task.FromResult(CriterionOutcome.Incomplete);
    }

    /// <summary>
    /// Every decision of the domain made until the moment given, the newest first; the ones in force at that moment are the ones nothing had replaced by then. None when one of them
    /// cannot be opened, since a list with a decision missing would say a criterion was not decided.
    /// </summary>
    /// <param name="actor">Who reads.</param>
    /// <param name="domainId">The domain of the decisions.</param>
    /// <param name="at">The moment, such as that of an annotation; now when none is given.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<IReadOnlyList<CriterionDecision>?> ReadAsync(ContentActor actor, int domainId, DateTimeOffset? at, CancellationToken cancellationToken)
    {
        var rows = await StoredAsync(actor, domainId, at, cancellationToken).ConfigureAwait(false);
        var lost = await DeclaredKeyLoss.ScopesAsync(dataSource, cancellationToken).ConfigureAwait(false);
        try
        {
            return rows.Exists(row => SealedValueRefusal.Of(lost, protectedContent, row.Question, row.Key) is not null) ? null : rows.ConvertAll(row => Opened(domainId, row));
        }
        catch (EnvelopeRefusedException)
        {
            return null;
        }
    }

    private async Task<CriterionOutcome> RecordCompleteAsync(int domainId, long personId, CriterionDraft draft, CancellationToken cancellationToken)
    {
        var transaction = await ContentTransaction.BeginAsync(dataSource, ContentActor.Person(personId), domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            if (!await DomainFunction.IsCurationAsync(transaction.AsCustodyScope(), personId, domainId, cancellationToken).ConfigureAwait(false))
            {
                return CriterionOutcome.NotCuration;
            }

            if (draft.Replaces is null && await IsRecordedAsync(transaction.AsCustodyScope(), (domainId, personId), draft, cancellationToken).ConfigureAwait(false))
            {
                return CriterionOutcome.AlreadyRecorded;
            }

            try
            {
                await InsertAsync(transaction.AsCustodyScope(), (domainId, personId), draft, cancellationToken).ConfigureAwait(false);
            }
            catch (PostgresException refused) when (refused.SqlState == CustodyStatements.ChainBrokenSqlState)
            {
                throw new CustodyChainBrokenException();
            }
            catch (PostgresException refused) when (refused.ConstraintName?.StartsWith("criterion_decision_replace", StringComparison.Ordinal) is true)
            {
                return CriterionOutcome.NotInForce;
            }
            catch (PostgresException refused) when (refused.ConstraintName == "criterion_decided_by_the_curation")
            {
                // The person holds another function in the domain since the check above, and the database is the one that saw it.
                return CriterionOutcome.NotCuration;
            }
            catch (PostgresException refused) when (refused.SqlState == PostgresErrorCodes.InsufficientPrivilege)
            {
                // With no grant left the row policy refuses first, by the code a missing privilege also has: only the function, read again, tells them apart.
                if (await IsCurationAsync(domainId, personId, cancellationToken).ConfigureAwait(false))
                {
                    throw;
                }

                return CriterionOutcome.NotCuration;
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return CriterionOutcome.Recorded;
        }
    }

    // The same new decision sent twice by the person is recorded once; a replacement sent twice is already refused by the one it replaces.
    private async Task<bool> IsRecordedAsync(CustodyScope scope, (int Domain, long Person) by, CriterionDraft draft, CancellationToken cancellationToken)
    {
        await NewTextTurn.TakeAsync(scope, by.Domain, by.Person, cancellationToken).ConfigureAwait(false);
        var rows = await RowsAsync(scope, ContentQueries.ReadCriterionDecisionsInForceOf, [new("person", NpgsqlDbType.Bigint, by.Person)], Stored, cancellationToken).ConfigureAwait(false);
        return rows.Exists(row => Says(by.Domain, row, draft));
    }

    // A decision that cannot be opened is not known to say the same, and the one sent is recorded.
    private bool Says(int domainId, StoredDecision row, CriterionDraft draft)
    {
        try
        {
            var decision = Opened(domainId, row);
            return (decision.Question, decision.Decision, decision.Reason) == (draft.Question!.Trim(), draft.Decision!.Trim(), draft.Reason!.Trim());
        }
        catch (EnvelopeRefusedException)
        {
            return false;
        }
    }

    private async Task InsertAsync(CustodyScope scope, (int Domain, long Person) by, CriterionDraft draft, CancellationToken cancellationToken)
    {
        var decided = await ScalarAsync(scope, (ContentQueries.InsertCriterionDecision, Sealed(by.Domain, by.Person, draft)), cancellationToken).ConfigureAwait(false);
        _ = await CustodyAppend.AppendOrRefuseAsync(scope, CustodyEvent.CriterionDecided(by.Person, (long)decided!), cancellationToken).ConfigureAwait(false);
        if (draft.Confirmed)
        {
            await FreeTextConfirmation.AppendAsync(scope, by.Domain, by.Person, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<bool> IsCurationAsync(int domainId, long personId, CancellationToken cancellationToken)
    {
        var transaction = await ContentTransaction.BeginAsync(dataSource, ContentActor.Person(personId), domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            return await DomainFunction.IsCurationAsync(transaction.AsCustodyScope(), personId, domainId, cancellationToken).ConfigureAwait(false);
        }
    }

    private Bound[] Sealed(int domainId, long personId, CriterionDraft draft)
    {
        using var sealing = protectedContent.Begin(ContentColumns.CriterionKey, domainId);
        return
        [
            new("domain", NpgsqlDbType.Integer, domainId), new("person", NpgsqlDbType.Bigint, personId), new("replaces", NpgsqlDbType.Bigint, draft.Replaces),
            new("question", NpgsqlDbType.Bytea, sealing.Seal(ContentColumns.CriterionQuestion, draft.Question!.Trim()).Envelope.ToArray()),
            new("decision", NpgsqlDbType.Bytea, sealing.Seal(ContentColumns.CriterionDecision, draft.Decision!.Trim()).Envelope.ToArray()),
            new("rationale", NpgsqlDbType.Bytea, sealing.Seal(ContentColumns.CriterionReason, draft.Reason!.Trim()).Envelope.ToArray()),
            new("epoch", NpgsqlDbType.Integer, sealing.Stored.Epoch), new("wrapped", NpgsqlDbType.Bytea, sealing.Stored.Wrapped.ToArray()),
        ];
    }

    private async Task<List<StoredDecision>> StoredAsync(ContentActor actor, int domainId, DateTimeOffset? at, CancellationToken cancellationToken)
    {
        var transaction = await ContentTransaction.BeginAsync(dataSource, actor, domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            return await RowsAsync(
                transaction.AsCustodyScope(), ContentQueries.ReadCriterionDecisions, [new("at", NpgsqlDbType.TimestampTz, at)], Stored, cancellationToken).ConfigureAwait(false);
        }
    }

    private static StoredDecision Stored(NpgsqlDataReader row) =>
        new(Reference(row, 0)!, row.GetFieldValue<byte[]>(2), row.GetFieldValue<byte[]>(3), row.GetFieldValue<byte[]>(4),
            new ContentKey(row.GetInt32(EpochColumn), row.GetFieldValue<byte[]>(WrappedColumn)))
        {
            Replaces = Reference(row, ReplacesColumn),
            ReplacedBy = Reference(row, ReplacedByColumn),
        };

    private static CriterionReference? Reference(NpgsqlDataReader row, int column) =>
        row.IsDBNull(column) ? null : new CriterionReference(row.GetInt64(column), row.GetFieldValue<DateTimeOffset>(column + 1));

    private CriterionDecision Opened(int domainId, StoredDecision row) =>
        new(
            row.Itself.Id,
            row.Itself.DecidedAt,
            protectedContent.Open(ContentColumns.CriterionQuestion, domainId, row.Question, row.Key),
            protectedContent.Open(ContentColumns.CriterionDecision, domainId, row.Decision, row.Key),
            protectedContent.Open(ContentColumns.CriterionReason, domainId, row.Reason, row.Key))
        {
            Replaces = row.Replaces,
            ReplacedBy = row.ReplacedBy,
        };

    private sealed record StoredDecision(CriterionReference Itself, byte[] Question, byte[] Decision, byte[] Reason, ContentKey Key)
    {
        public CriterionReference? Replaces { get; init; }

        public CriterionReference? ReplacedBy { get; init; }
    }
}
