using System.Data;
using Npgsql;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Content.Assigning;

/// <summary>What a person still has to annotate, read in their own name: the rows of anyone else are out of reach, and nothing here tells that another person has an item too.</summary>
public sealed class WorkList
{
    private const int MostTaken = 100;
    private const int MostPages = 10_000;
    private readonly NpgsqlDataSource dataSource;
    private readonly TimeSpan lifetime;

    /// <summary>The list over the database.</summary>
    /// <param name="dataSource">The source of the connections, with the application's credential.</param>
    /// <param name="lifetime">How long a draft lasts after its last change; one past it marks no item.</param>
    public WorkList(NpgsqlDataSource dataSource, TimeSpan lifetime)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(lifetime, TimeSpan.Zero);
        this.dataSource = dataSource;
        this.lifetime = lifetime;
    }

    /// <summary>How much the person still has to annotate in the domain.</summary>
    /// <param name="domainId">The domain.</param>
    /// <param name="personId">The person, who reads their own.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<WorkTotals> TotalsAsync(int domainId, long personId, CancellationToken cancellationToken)
    {
        var transaction = await ContentTransaction.BeginAsync(dataSource, ContentActor.Person(personId), domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            return await CountingAsync(transaction, personId, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>A page of what the person still has to annotate in the domain, in the order drawn for them, and the totals, both as they were at one moment.</summary>
    /// <param name="domainId">The domain.</param>
    /// <param name="personId">The person, who reads their own.</param>
    /// <param name="request">The filter and the page.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<WorkPage> PageAsync(int domainId, long personId, WorkRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.Take);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(request.Take, MostTaken);
        var transaction = await ContentTransaction.BeginAsync(dataSource, ContentActor.Person(personId), domainId, IsolationLevel.RepeatableRead, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var totals = await CountingAsync(transaction, personId, cancellationToken).ConfigureAwait(false);
            var left = request.Drafted switch { null => totals.Items, true => totals.Drafted, false => totals.Items - totals.Drafted };
            var pages = (int)Math.Clamp((left + request.Take - 1) / request.Take, 1, MostPages);
            var page = Math.Clamp(request.Page, 1, pages);
            Bound[] values =
            [
                .. ValuesOf(personId), new("drafted", NpgsqlDbType.Boolean, request.Drafted),
                new("take", NpgsqlDbType.Integer, request.Take), new("skip", NpgsqlDbType.Integer, (page - 1) * request.Take),
            ];
            var items = await RowsAsync(transaction.AsCustodyScope(), ContentQueries.ReadMyWork, values, ItemOf, cancellationToken).ConfigureAwait(false);
            return new WorkPage(totals, page, pages, items);
        }
    }

    /// <summary>How the item is in the queue of the person. An item that comes back is told apart from a new one only to the server, never to the person.</summary>
    /// <param name="domainId">The domain.</param>
    /// <param name="personId">The person, who reads their own.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<ItemReach> ReachAsync(int domainId, long personId, long itemId, CancellationToken cancellationToken)
    {
        var transaction = await ContentTransaction.BeginAsync(dataSource, ContentActor.Person(personId), domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            Bound[] values = [.. ValuesOf(personId), new("item", NpgsqlDbType.Bigint, itemId)];
            return (ItemReach)(await ScalarAsync(transaction.AsCustodyScope(), (ContentQueries.ReadItemReach, values), cancellationToken).ConfigureAwait(false) as int? ?? 0);
        }
    }

    private async Task<WorkTotals> CountingAsync(ContentTransaction transaction, long personId, CancellationToken cancellationToken) =>
        (await RowsAsync(
            transaction.AsCustodyScope(), ContentQueries.ReadMyWorkTotals, ValuesOf(personId), row => new WorkTotals(row.GetInt64(0), row.GetInt64(1)), cancellationToken)
            .ConfigureAwait(false)).SingleOrDefault() ?? new WorkTotals(0, 0);

    private Bound[] ValuesOf(long personId) => [new("person", NpgsqlDbType.Bigint, personId), new("lifetime", NpgsqlDbType.Interval, lifetime)];

    private static AssignedItem ItemOf(NpgsqlDataReader row) =>
        new(row.GetInt64(0), row.IsDBNull(1) ? null : row.GetString(1), row.GetBoolean(2));
}
