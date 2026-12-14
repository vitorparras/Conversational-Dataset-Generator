using Core.Persistence.Content;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain.Append;
using Core.Persistence.Domains;
using Npgsql;
using NpgsqlTypes;

namespace Core.Persistence.Ingestion;

/// <summary>
/// The counts of a domain, read under the grant in force of the person and recorded in the chain in the same transaction, which names the grant and the batch and never a count:
/// aggregates over the tables of content, with no column of text. Without a grant nothing is read nor recorded; a count the chain did not record is not given.
/// </summary>
public sealed class ProgressCounts
{
    private readonly NpgsqlDataSource dataSource;

    /// <summary>The counts are read through the data source built with the application's credential, and recorded in the chain of the same source.</summary>
    public ProgressCounts(NpgsqlDataSource dataSource)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        this.dataSource = dataSource;
    }

    /// <summary>The counts of the domain, or of one batch of it when one is given.</summary>
    /// <param name="personId">The person who reads.</param>
    /// <param name="domainId">The domain of work.</param>
    /// <param name="batchId">The batch, or null for the domain whole.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public Task<ProgressRead> ReadAsync(long personId, int domainId, long? batchId, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(personId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(domainId);
        if (batchId is <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(batchId), batchId, "A batch is named by a positive identifier.");
        }

        return ReadingAsync(personId, domainId, batchId, cancellationToken);
    }

    private static async Task<Dictionary<string, long>> CountsAsync(ContentTransaction transaction, string statement, long? batchId, CancellationToken cancellationToken)
    {
        var command = transaction.CreateCommand(statement);
        await using (command.ConfigureAwait(false))
        {
            _ = command.Parameters.Add(new NpgsqlParameter("batch", NpgsqlDbType.Bigint) { Value = batchId is { } batch ? batch : DBNull.Value });
            var counts = new Dictionary<string, long>(StringComparer.Ordinal);
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    counts[reader.GetString(0)] = reader.GetInt64(1);
                }
            }

            return counts;
        }
    }

    private static async Task<Dictionary<long, Dictionary<CollectionCondition, long>>> ConditionsAsync(ContentTransaction transaction, long? batchId, CancellationToken cancellationToken)
    {
        var command = transaction.CreateCommand(ContentQueries.ReadConditionCounts);
        await using (command.ConfigureAwait(false))
        {
            _ = command.Parameters.Add(new NpgsqlParameter("batch", NpgsqlDbType.Bigint) { Value = batchId is { } asked ? asked : DBNull.Value });
            var counts = new Dictionary<long, Dictionary<CollectionCondition, long>>();
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    var batch = reader.GetInt64(0);
                    if (!counts.TryGetValue(batch, out var ofTheBatch))
                    {
                        ofTheBatch = [];
                        counts[batch] = ofTheBatch;
                    }

                    ofTheBatch[ItemListing.ConditionOf(reader.GetString(1))] = reader.GetInt64(2);
                }
            }

            return counts;
        }
    }

    private async Task<ProgressRead> ReadingAsync(long personId, int domainId, long? batchId, CancellationToken cancellationToken)
    {
        var transaction = await ContentTransaction.BeginAsync(dataSource, ContentActor.Person(personId), domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            // The grant is looked up first, so that a person without one leaves no reading of the content tables.
            if (await DomainGrantRegistry.InForceAsync(transaction.CreateCommand, personId, domainId, cancellationToken).ConfigureAwait(false) is not { } grant)
            {
                return new ProgressRead { Outcome = ProgressOutcome.WithoutGrant };
            }

            var batches = await CountsAsync(transaction, ContentQueries.ReadBatchStateCounts, batchId, cancellationToken).ConfigureAwait(false);
            if (batchId is not null && batches.Count == 0)
            {
                return new ProgressRead { Outcome = ProgressOutcome.NotFound };
            }

            var conditions = await ConditionsAsync(transaction, batchId, cancellationToken).ConfigureAwait(false);

            // The record commits with the reading or neither stays: a refusal of the chain rolls the reading back.
            var scope = transaction.AsCustodyScope();
            var recorded = await CustodyAppend.AppendAsync(scope, CustodyEvent.MetricsRead(personId, domainId, grant, batchId), cancellationToken).ConfigureAwait(false);
            if ((await CustodyAppend.CommitIfAppendedAsync(scope, recorded, cancellationToken).ConfigureAwait(false)).Outcome != CustodyOutcome.Appended)
            {
                return new ProgressRead { Outcome = ProgressOutcome.NotRecorded };
            }

            return new ProgressRead
            {
                Outcome = ProgressOutcome.Read,
                Conditions = conditions.Values.SelectMany(ofTheBatch => ofTheBatch).GroupBy(count => count.Key).ToDictionary(sum => sum.Key, sum => sum.Sum(count => count.Value)),
                ConditionsByBatch = conditions.ToDictionary(ofTheBatch => ofTheBatch.Key, ofTheBatch => (IReadOnlyDictionary<CollectionCondition, long>)ofTheBatch.Value),
                Batches = batchId is null ? batches.ToDictionary(count => Enum.Parse<BatchState>(count.Key, ignoreCase: true), count => count.Value) : [],
            };
        }
    }
}
