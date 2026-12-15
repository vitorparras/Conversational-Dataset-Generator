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

    /// <summary>Keeps what the person marked on an item they have, in the place of what they had marked before.</summary>
    /// <param name="domainId">The domain of the session.</param>
    /// <param name="personId">The person of the session.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="draft">What was marked.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    public async Task<DraftOutcome> KeepAsync(int domainId, long personId, long itemId, AnnotationDraft draft, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var transaction = await ContentTransaction.BeginAsync(dataSource, ContentActor.Person(personId), domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var scope = transaction.AsCustodyScope();
            try
            {
                if (await ScalarAsync(scope, (ContentQueries.ReadAssignmentsInForce, TargetOf(personId, itemId)), cancellationToken).ConfigureAwait(false) is null)
                {
                    return DraftOutcome.NotAssigned;
                }

                _ = await ScalarAsync(scope, (ContentQueries.InsertDraft, Values(domainId, personId, itemId, draft)), cancellationToken).ConfigureAwait(false);
            }
            catch (PostgresException failed) when (failed.SqlState == CustodyStatements.ChainBrokenSqlState)
            {
                return DraftOutcome.ChainBroken;
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return DraftOutcome.Kept;
        }
    }

    /// <summary>The draft of the person on the item; none when there is none, when it is past its term, or when the item left them since.</summary>
    /// <param name="domainId">The domain of the session.</param>
    /// <param name="personId">The person of the session, who reads their own.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<AnnotationDraft?> OfAsync(int domainId, long personId, long itemId, CancellationToken cancellationToken)
    {
        var transaction = await ContentTransaction.BeginAsync(dataSource, ContentActor.Person(personId), domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            return (await RowsAsync(
                transaction.AsCustodyScope(), ContentQueries.ReadDraft, [.. TargetOf(personId, itemId), LifetimeOf()], Read, cancellationToken).ConfigureAwait(false)).SingleOrDefault();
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

    private static Bound[] TargetOf(long personId, long itemId) => [new("person", NpgsqlDbType.Bigint, personId), new("item", NpgsqlDbType.Bigint, itemId)];

    private static Bound[] Values(int domainId, long personId, long itemId, AnnotationDraft draft) =>
    [
        new("domain", NpgsqlDbType.Integer, domainId), .. TargetOf(personId, itemId),
        new("undecided", NpgsqlDbType.Boolean, draft.Undecided), new("reason", NpgsqlDbType.Text, draft.Reason), new("categories", NpgsqlDbType.Text, draft.Categories),
        new("principal", NpgsqlDbType.Text, draft.Principal), new("tied", NpgsqlDbType.Boolean, draft.PrincipalTied), new("axes", NpgsqlDbType.Text, draft.AxisValues),
        new("whole", NpgsqlDbType.Boolean, draft.Whole), new("support", NpgsqlDbType.Text, draft.Support),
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
