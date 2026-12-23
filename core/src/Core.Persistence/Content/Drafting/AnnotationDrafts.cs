using System.Data;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Domains;
using Npgsql;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Content.Drafting;

/// <summary>
/// The drafts of the annotation: what each person marked on an item and has not recorded, kept for them alone until it is recorded or until the lifetime the installation declares passes
/// without a change. A draft past its term is never given back, whether the discard has run or not.
/// </summary>
public sealed class AnnotationDrafts
{
    // Of the drafts kept at the same moment, whoever they are of, the database lets one through at a time, as the chain does.
    private static readonly RetryPlan Plan = RetryPlan.OfTheChain();
    private readonly NpgsqlDataSource dataSource;
    private readonly TimeSpan lifetime;

    /// <summary>The drafts over the database.</summary>
    /// <param name="dataSource">The source of the connections, with the application's credential.</param>
    /// <param name="lifetime">How long a draft lasts after its last change.</param>
    public AnnotationDrafts(NpgsqlDataSource dataSource, TimeSpan lifetime)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(lifetime, TimeSpan.Zero);
        this.dataSource = dataSource;
        this.lifetime = lifetime;
    }

    /// <summary>The last annotation the person recorded of the target of a draft, which the draft is kept after; none when there is none.</summary>
    /// <param name="domainId">The domain of the session.</param>
    /// <param name="personId">The person of the session.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="whole">Whether the target is the whole material the item is of.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<long?> LastRecordedAsync(int domainId, long personId, long itemId, bool whole, CancellationToken cancellationToken)
    {
        var transaction = await ContentTransaction.BeginAsync(dataSource, ContentActor.Person(personId), domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            Bound[] values = [.. TargetOf(personId, itemId), new("whole", NpgsqlDbType.Boolean, whole)];
            return await ScalarAsync(transaction.AsCustodyScope(), (ContentQueries.ReadLastRecorded, values), cancellationToken).ConfigureAwait(false) as long?;
        }
    }

    /// <summary>
    /// Keeps what the person marked on an item they have, in the place of what they had marked before at the same level. The transaction is serializable, as the recording and the emptying are, so a draft that
    /// crosses one of them is either removed by it or never written; it runs again when it meets another writing.
    /// </summary>
    /// <param name="domainId">The domain of the session.</param>
    /// <param name="personId">The person of the session.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="draft">What was marked.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    public Task<DraftOutcome> KeepAsync(int domainId, long personId, long itemId, AnnotationDraft draft, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        return ConflictRetry.RunAsync(
            () => OnceAsync(domainId, personId, itemId, draft, cancellationToken), outcome => outcome == DraftOutcome.Conflicted, Plan, cancellationToken);
    }

    /// <summary>The drafts of the person on the item, of the item and of the whole material of it, the last one kept first; one past its term, or from before the item left them, is not given.</summary>
    /// <param name="domainId">The domain of the session.</param>
    /// <param name="personId">The person of the session, who reads their own.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<IReadOnlyList<AnnotationDraft>> OfAsync(int domainId, long personId, long itemId, CancellationToken cancellationToken)
    {
        var transaction = await ContentTransaction.BeginAsync(dataSource, ContentActor.Person(personId), domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            return await RowsAsync(
                transaction.AsCustodyScope(), ContentQueries.ReadDraft, [.. TargetOf(personId, itemId), LifetimeOf()], Read, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Removes, in every domain, the drafts past their term.</summary>
    /// <param name="cancellationToken">Cancels the removal.</param>
    public async Task DiscardExpiredAsync(CancellationToken cancellationToken)
    {
        foreach (var domain in await new DomainListing(dataSource).ListAsync(cancellationToken).ConfigureAwait(false))
        {
            await DiscardExpiredAsync(domain.Id, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<DraftOutcome> OnceAsync(int domainId, long personId, long itemId, AnnotationDraft draft, CancellationToken cancellationToken)
    {
        var transaction = await ContentTransaction.BeginAsync(
            dataSource, ContentActor.Person(personId), domainId, IsolationLevel.Serializable, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var scope = transaction.AsCustodyScope();
            try
            {
                var reach = await ScalarAsync(scope, (ContentQueries.ReadItemReach, [.. TargetOf(personId, itemId), LifetimeOf()]), cancellationToken).ConfigureAwait(false) as int?;
                if (reach is null || (reach == (int)ItemReach.ForTheWhole && !draft.Whole))
                {
                    return DraftOutcome.NotAssigned;
                }

                if (await ScalarAsync(scope, (ContentQueries.InsertDraft, [.. Values(domainId, personId, itemId, draft), LifetimeOf()]), cancellationToken).ConfigureAwait(false) is null)
                {
                    return DraftOutcome.Superseded;
                }

                await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
                return DraftOutcome.Kept;
            }
            catch (PostgresException failed) when (failed.SqlState == CustodyStatements.ChainBrokenSqlState)
            {
                return DraftOutcome.ChainBroken;
            }
            catch (PostgresException failed) when (failed.SqlState == PostgresErrorCodes.SerializationFailure)
            {
                return DraftOutcome.Conflicted;
            }
        }
    }

    private static Bound[] TargetOf(long personId, long itemId) => [new("person", NpgsqlDbType.Bigint, personId), new("item", NpgsqlDbType.Bigint, itemId)];

    private static Bound[] Values(int domainId, long personId, long itemId, AnnotationDraft draft) =>
    [
        new("domain", NpgsqlDbType.Integer, domainId), .. TargetOf(personId, itemId),
        new("undecided", NpgsqlDbType.Boolean, draft.Undecided), new("reason", NpgsqlDbType.Text, draft.Reason), new("categories", NpgsqlDbType.Text, draft.Categories),
        new("principal", NpgsqlDbType.Text, draft.Principal), new("tied", NpgsqlDbType.Boolean, draft.PrincipalTied), new("axes", NpgsqlDbType.Text, draft.AxisValues),
        new("whole", NpgsqlDbType.Boolean, draft.Whole), new("support", NpgsqlDbType.Text, draft.Support), new("after", NpgsqlDbType.Bigint, draft.After),
    ];

    private static AnnotationDraft Read(NpgsqlDataReader row)
    {
        string? Text(int at) => row.IsDBNull(at) ? null : row.GetString(at);
        return new AnnotationDraft
        {
            Undecided = row.GetBoolean(0),
            Reason = Text(1),
            Categories = Text(2),
            Principal = Text(3),
            PrincipalTied = row.GetBoolean(4),
            AxisValues = Text(5),
            Whole = row.GetBoolean(6),
            SavedAt = row.GetFieldValue<DateTimeOffset>(7),
            Support = Text(8),
        };
    }

    private async Task DiscardExpiredAsync(int domainId, CancellationToken cancellationToken)
    {
        var transaction = await ContentTransaction.BeginAsync(dataSource, ContentActor.Of(SystemWork.DraftDiscard), domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            _ = await ScalarAsync(transaction.AsCustodyScope(), (ContentQueries.RemoveExpiredDrafts, [LifetimeOf()]), cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private Bound LifetimeOf() => new("lifetime", NpgsqlDbType.Interval, lifetime);
}
