using System.Data;
using Core.Persistence.Content;
using Core.Persistence.People;
using Npgsql;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Ingestion;

/// <summary>The list of the stock of one domain: the items of its accepted batches, read in the transaction of that domain, so the row policy hides every other.</summary>
public sealed class ItemListing
{
    private const int MostTaken = 101;
    private const int MostSkipped = 1_000_000;
    private readonly NpgsqlDataSource dataSource;

    /// <summary>The list is read through the data source built with the application's credential.</summary>
    public ItemListing(NpgsqlDataSource dataSource)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        this.dataSource = dataSource;
    }

    /// <summary>A page of the items of the domain, the newest first.</summary>
    /// <param name="actor">Who reads the list.</param>
    /// <param name="domainId">The domain of work.</param>
    /// <param name="filter">The batch, the condition, the form, the origin, who submitted and the page.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public Task<IReadOnlyList<CollectionEntry>> PageAsync(ContentActor actor, int domainId, CollectionFilter filter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(domainId);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentOutOfRangeException.ThrowIfNegative(filter.Skip);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(filter.Skip, MostSkipped);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(filter.Take);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(filter.Take, MostTaken);
        if (filter.Annotation is not null)
        {
            throw new ArgumentException("A reader may not reach the annotations of others, so only the counted page filters by how far they are.", nameof(filter));
        }

        return ReadingAsync(actor, domainId, filter, cancellationToken);
    }

    /// <summary>
    /// The totals of the filter and the page asked of it, both read in one transaction that sees the stock as it was at its first reading: an item that comes in or leaves meanwhile
    /// is in both or in neither. A page past the last is the last. Each item of the page comes with how far its annotation is: the curation that reads the list does not reach the
    /// annotations, so once the reader is known to reach the domain the reading goes on as the work of the system that counts them, and takes out only the counts.
    /// Any grant in the domain passes here: that only the curation reads the page is the gate of the route.
    /// </summary>
    /// <param name="actor">Who reads the list.</param>
    /// <param name="domainId">The domain of work.</param>
    /// <param name="filter">The batch, the condition, the form, how far the annotation is and the size of the page; its skip is not looked at.</param>
    /// <param name="asked">The page asked, from one.</param>
    /// <param name="pagesOf">How many pages a number of items takes on the screen, at least one.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public Task<CollectionPage> CountedPageAsync(ContentActor actor, int domainId, CollectionFilter filter, int asked, Func<long, int> pagesOf, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(domainId);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(filter.Take);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(filter.Take, MostTaken);
        ArgumentNullException.ThrowIfNull(pagesOf);
        return CountedReadingAsync(actor, domainId, filter, asked, pagesOf, cancellationToken);
    }

    /// <summary>Who submitted the accepted batches of the domain, by identifier, each once, as the filter offers them.</summary>
    /// <param name="actor">Who reads the list.</param>
    /// <param name="domainId">The domain of work.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public Task<IReadOnlyList<long>> SubmittersAsync(ContentActor actor, int domainId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(domainId);
        return SubmittersReadingAsync(actor, domainId, cancellationToken);
    }

    private async Task<IReadOnlyList<long>> SubmittersReadingAsync(ContentActor actor, int domainId, CancellationToken cancellationToken)
    {
        var transaction = await ContentTransaction.BeginAsync(dataSource, actor, domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var command = transaction.CreateCommand(ContentQueries.ReadCollectionSubmitters);
            await using (command.ConfigureAwait(false))
            {
                var people = new List<long>();
                var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                await using (reader.ConfigureAwait(false))
                {
                    while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                    {
                        people.Add(reader.GetInt64(0));
                    }
                }

                return people;
            }
        }
    }

    private static void Bind(NpgsqlCommand command, CollectionFilter filter)
    {
        _ = command.Parameters.Add(new NpgsqlParameter("item", NpgsqlDbType.Bigint) { Value = filter.Item is { } item ? item : DBNull.Value });
        _ = command.Parameters.Add(new NpgsqlParameter("batch", NpgsqlDbType.Bigint) { Value = filter.Batch is { } batch ? batch : DBNull.Value });
        _ = command.Parameters.Add(new NpgsqlParameter("condition", NpgsqlDbType.Text) { Value = filter.Condition is { } condition ? CodeOf(condition) : DBNull.Value });
        _ = command.Parameters.Add(new NpgsqlParameter("form", NpgsqlDbType.Text) { Value = filter.Form is { } form ? form : DBNull.Value });
        _ = command.Parameters.Add(new NpgsqlParameter("origin", NpgsqlDbType.Text) { Value = filter.Origin is { } origin ? origin : DBNull.Value });
        _ = command.Parameters.Add(new NpgsqlParameter("submitter", NpgsqlDbType.Bigint) { Value = filter.SubmittedBy is { } submitter ? submitter : DBNull.Value });
        _ = command.Parameters.Add(new NpgsqlParameter("standing", NpgsqlDbType.Text) { Value = filter.Annotation is { } annotation ? CodeOf(annotation) : DBNull.Value });
        _ = command.Parameters.Add(new NpgsqlParameter("annotation", NpgsqlDbType.Text) { Value = PersonFunctions.Annotation });
    }

    private static string CodeOf(CollectionCondition condition) => condition switch
    {
        CollectionCondition.Emptied => "emptied",
        CollectionCondition.Reversal => "reversal",
        _ => "held",
    };

    private static string CodeOf(CollectionAnnotation annotation) => annotation switch
    {
        CollectionAnnotation.Closed => "closed",
        CollectionAnnotation.Waiting => "waiting",
        _ => "none",
    };

    internal static CollectionCondition ConditionOf(string code) => code switch
    {
        "emptied" => CollectionCondition.Emptied,
        "reversal" => CollectionCondition.Reversal,
        _ => CollectionCondition.Held,
    };

    private static CollectionAnnotation AnnotationOf(string code) => code switch
    {
        "closed" => CollectionAnnotation.Closed,
        "waiting" => CollectionAnnotation.Waiting,
        _ => CollectionAnnotation.None,
    };

    private async Task<CollectionPage> CountedReadingAsync(ContentActor actor, int domainId, CollectionFilter filter, int asked, Func<long, int> pagesOf, CancellationToken cancellationToken)
    {
        var transaction = await ContentTransaction.BeginAsync(dataSource, actor, domainId, IsolationLevel.RepeatableRead, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var scope = transaction.AsCustodyScope();
            if (await ScalarAsync(scope, (ContentQueries.ReadReachedDomain, []), cancellationToken).ConfigureAwait(false) is null)
            {
                return new(new(0, 0), 1, []);
            }

            await ContentTransaction.DeclareInScopeAsync(scope, ContentActor.Of(SystemWork.Assignment), domainId, cancellationToken).ConfigureAwait(false);
            var totals = await CountingAsync(transaction, filter, cancellationToken).ConfigureAwait(false);
            var page = Math.Clamp(asked, 1, pagesOf(totals.Items));
            var skip = Math.Min((long)(page - 1) * filter.Take, MostSkipped);
            var rows = await ReadingAsync(transaction, filter with { Skip = (int)skip }, cancellationToken).ConfigureAwait(false);
            Bound[] shown =
            [
                new("items", (NpgsqlDbType)((int)NpgsqlDbType.Array + (int)NpgsqlDbType.Bigint), rows.Select(row => row.Id).ToArray()),
                new("annotation", NpgsqlDbType.Text, PersonFunctions.Annotation),
            ];
            var standings = (await RowsAsync(scope, ContentQueries.ReadAnnotationStandings, shown, row => (Id: row.GetInt64(0), Code: row.GetString(1)), cancellationToken)
                .ConfigureAwait(false)).ToDictionary(standing => standing.Id, standing => AnnotationOf(standing.Code));
            return new(totals, page, [.. rows.Select(row => row with { Annotation = standings[row.Id] })]);
        }
    }

    private async Task<IReadOnlyList<CollectionEntry>> ReadingAsync(ContentActor actor, int domainId, CollectionFilter filter, CancellationToken cancellationToken)
    {
        var transaction = await ContentTransaction.BeginAsync(dataSource, actor, domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            return await ReadingAsync(transaction, filter, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task<IReadOnlyList<CollectionEntry>> ReadingAsync(ContentTransaction transaction, CollectionFilter filter, CancellationToken cancellationToken)
    {
        var command = transaction.CreateCommand(ContentQueries.ReadCollection);
        await using (command.ConfigureAwait(false))
        {
            Bind(command, filter);
            _ = command.Parameters.Add(new NpgsqlParameter("take", NpgsqlDbType.Integer) { Value = filter.Take });
            _ = command.Parameters.Add(new NpgsqlParameter("skip", NpgsqlDbType.Integer) { Value = filter.Skip });
            var entries = new List<CollectionEntry>();
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    entries.Add(new(
                        reader.GetInt64(0),
                        reader.GetInt64(1),
                        reader.GetFieldValue<DateTimeOffset>(2),
                        await reader.IsDBNullAsync(3, cancellationToken).ConfigureAwait(false) ? null : reader.GetString(3),
                        ConditionOf(reader.GetString(4))));
                }
            }

            return entries;
        }
    }

    private static async Task<CollectionTotals> CountingAsync(ContentTransaction transaction, CollectionFilter filter, CancellationToken cancellationToken)
    {
        var command = transaction.CreateCommand(ContentQueries.ReadCollectionTotals);
        await using (command.ConfigureAwait(false))
        {
            Bind(command, filter);
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                return await reader.ReadAsync(cancellationToken).ConfigureAwait(false) ? new(reader.GetInt64(0), reader.GetInt64(1)) : new(0, 0);
            }
        }
    }
}
