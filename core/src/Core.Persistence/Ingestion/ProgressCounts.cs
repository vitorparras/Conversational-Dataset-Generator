using Core.Ingestion.Contracts.Measuring;
using Core.Persistence.Content;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Custody.Chain.Append;
using Core.Persistence.Domains;
using Core.Persistence.People;
using Npgsql;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Ingestion;

/// <summary>
/// The counts of a domain, read under the grant in force of the person and recorded in the chain in the same transaction, which names the grant and the batch and never a count:
/// aggregates over the tables of content, with no column of text. Without a grant nothing is read nor recorded; a count the chain did not record is not given. The counts given are the ones
/// last published: a batch, or a campaign, publishes the counts of the reading only when each part stayed the same or changed by the limit (0088), so that two readings apart never give
/// back a count hidden.
/// </summary>
public sealed class ProgressCounts
{
    // One reading publishes at a time in a domain, so that two never replace the same counts from the same last ones; a measurement takes the turn too, to keep what was told.
    internal const string Turn = "SELECT pg_advisory_xact_lock(hashtext('published_count:' || @domain))";
    private const NpgsqlDbType IntegerArray = (NpgsqlDbType)((int)NpgsqlDbType.Array + (int)NpgsqlDbType.Integer);

    // The parts of a batch, in the order they are published.
    private static readonly CollectionCondition[] BatchParts = [CollectionCondition.Held, CollectionCondition.Emptied, CollectionCondition.Reversal];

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
    /// <param name="limit">The limit of the small slice the domain declares, which a part must change by before its count is replaced.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public Task<ProgressRead> ReadAsync(long personId, int domainId, long? batchId, int limit, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(personId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(domainId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        if (batchId is <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(batchId), batchId, "A batch is named by a positive identifier.");
        }

        return RecordedAsync(personId, domainId, batchId, limit, cancellationToken);
    }

    /// <summary>The campaign as the progress tells it, published again first when it may be: another screen that counts the same items starts from it. The person stays declared.</summary>
    internal static async Task<ProgressCampaign?> TellCampaignAsync(CustodyScope scope, long personId, int domainId, int limit, CancellationToken cancellationToken)
    {
        _ = await ScalarAsync(scope, (Turn, [new("domain", NpgsqlDbType.Integer, domainId)]), cancellationToken).ConfigureAwait(false);
        var published = await RowsAsync(scope, ContentQueries.ReadPublishedCounts, [], PublishedOf, cancellationToken).ConfigureAwait(false);
        return (await CampaignAsync(scope, personId, domainId, published, limit, cancellationToken).ConfigureAwait(false))?.Campaign;
    }

    /// <summary>The reading, or none when the chain is already broken: publishing writes to the content, which the broken chain refuses before the record is even tried.</summary>
    private async Task<ProgressRead> RecordedAsync(long personId, int domainId, long? batchId, int limit, CancellationToken cancellationToken)
    {
        try
        {
            return await ReadingAsync(personId, domainId, batchId, limit, cancellationToken).ConfigureAwait(false);
        }
        catch (PostgresException failed) when (failed.SqlState == CustodyStatements.ChainBrokenSqlState)
        {
            return new ProgressRead { Outcome = ProgressOutcome.NotRecorded };
        }
    }

    /// <summary>The counts last published of the batch or of the campaign, replaced by the ones of the reading when these may replace them.</summary>
    private static async Task<Published> PublishAsync(CustodyScope scope, Subject subject, Published? last, long[] current, int limit, CancellationToken cancellationToken)
    {
        if (!SuccessiveCountsRule.Publishes(last?.Parts, current, limit))
        {
            return last!;
        }

        Bound[] values =
        [
            new("domain", NpgsqlDbType.Integer, subject.DomainId), new("batch", NpgsqlDbType.Bigint, subject.Batch), new("campaign", NpgsqlDbType.Bigint, subject.Campaign),
            new("parts", IntegerArray, current.Select(part => checked((int)part)).ToArray()),
        ];
        var at = await RowsAsync(scope, ContentQueries.InsertPublishedCount, values, row => row.GetFieldValue<DateTimeOffset>(0), cancellationToken).ConfigureAwait(false);
        return new Published(subject.Batch, subject.Campaign, current, at.Single());
    }

    /// <summary>
    /// The campaign open in the domain or, with none open, the last one closed, with the counts it last published and the items its measurements measured; read by the system, since an
    /// annotation of another, and a measurement, are hidden from a person.
    /// </summary>
    private static async Task<(ProgressCampaign Campaign, DateTimeOffset At)?> CampaignAsync(
        CustodyScope scope, long personId, int domainId, IReadOnlyList<Published> published, int limit, CancellationToken cancellationToken)
    {
        await ContentTransaction.DeclareInScopeAsync(scope, ContentActor.Of(SystemWork.Assignment), domainId, cancellationToken).ConfigureAwait(false);
        var latest = (await RowsAsync(scope, ContentQueries.ReadLatestCampaign, [], row => (Id: row.GetInt64(0), Number: row.GetInt32(1), Pair: row.GetInt32(4), Open: row.IsDBNull(14)), cancellationToken)
            .ConfigureAwait(false)).ToArray();
        long[] current = [];
        List<long> measured = [];
        if (latest is [var campaign])
        {
            Bound[] asked = [new("campaign", NpgsqlDbType.Bigint, campaign.Id), new("annotation", NpgsqlDbType.Text, PersonFunctions.Annotation)];
            current = (await RowsAsync(scope, ContentQueries.ReadCampaignAdvance, asked, row => CampaignParts.Of(row.GetInt32(0), row.GetInt32(1), row.GetInt32(2), row.GetInt32(3)), cancellationToken)
                .ConfigureAwait(false)).SingleOrDefault(CampaignParts.Of(0, 0, 0, 0));
            Bound[] ofTheCampaign = [new("campaign", NpgsqlDbType.Bigint, campaign.Id)];
            measured = [.. await RowsAsync(scope, ContentQueries.ReadMeasuredItems, ofTheCampaign, row => (long)row.GetInt32(0), cancellationToken).ConfigureAwait(false)];
        }

        await ContentTransaction.DeclareInScopeAsync(scope, ContentActor.Person(personId), domainId, cancellationToken).ConfigureAwait(false);
        if (latest is not [var opened])
        {
            return null;
        }

        var kept = await PublishAsync(scope, new Subject(domainId, null, opened.Id), published.FirstOrDefault(row => row.Campaign == opened.Id), current, limit, cancellationToken)
            .ConfigureAwait(false);
        var parts = kept.Parts;
        return (new ProgressCampaign(opened.Number, opened.Open, opened.Pair, parts[0], parts[1], parts[3], parts[5], measured is [] ? null : measured), kept.At);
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

    private async Task<ProgressRead> ReadingAsync(long personId, int domainId, long? batchId, int limit, CancellationToken cancellationToken)
    {
        var transaction = await ContentTransaction.BeginAsync(dataSource, ContentActor.Person(personId), domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            // The grant is looked up first, so that a person without one leaves no reading of the content tables.
            if (await DomainGrantRegistry.InForceAsync(transaction.CreateCommand, personId, domainId, cancellationToken).ConfigureAwait(false) is not { } grant)
            {
                return new ProgressRead { Outcome = ProgressOutcome.WithoutGrant };
            }

            var scope = transaction.AsCustodyScope();
            _ = await ScalarAsync(scope, (Turn, [new("domain", NpgsqlDbType.Integer, domainId)]), cancellationToken).ConfigureAwait(false);
            var batches = await CountsAsync(transaction, ContentQueries.ReadBatchStateCounts, batchId, cancellationToken).ConfigureAwait(false);
            if (batchId is not null && batches.Count == 0)
            {
                return new ProgressRead { Outcome = ProgressOutcome.NotFound };
            }

            var conditions = await ConditionsAsync(transaction, batchId, cancellationToken).ConfigureAwait(false);
            var published = await RowsAsync(scope, ContentQueries.ReadPublishedCounts, [], PublishedOf, cancellationToken).ConfigureAwait(false);
            var shown = new Dictionary<long, IReadOnlyDictionary<CollectionCondition, long>>();
            DateTimeOffset? at = null;
            foreach (var (batch, read) in conditions)
            {
                var kept = await PublishAsync(scope, new Subject(domainId, batch, null), published.FirstOrDefault(row => row.Batch == batch),
                    [.. BatchParts.Select(part => read.GetValueOrDefault(part))], limit, cancellationToken).ConfigureAwait(false);
                shown[batch] = BatchParts.Zip(kept.Parts).Where(part => part.Second != 0).ToDictionary(part => part.First, part => part.Second);
                at = at > kept.At ? at : kept.At;
            }

            var campaign = batchId is null ? await CampaignAsync(scope, personId, domainId, published, limit, cancellationToken).ConfigureAwait(false) : null;
            at = campaign is { } ofTheCampaign && !(at > ofTheCampaign.At) ? ofTheCampaign.At : at;

            // The record commits with the reading or neither stays: a refusal of the chain rolls the reading back, and the counts it published with it.
            var recorded = await CustodyAppend.AppendAsync(scope, CustodyEvent.MetricsRead(personId, domainId, grant, batchId), cancellationToken).ConfigureAwait(false);
            if ((await CustodyAppend.CommitIfAppendedAsync(scope, recorded, cancellationToken).ConfigureAwait(false)).Outcome != CustodyOutcome.Appended)
            {
                return new ProgressRead { Outcome = ProgressOutcome.NotRecorded };
            }

            return new ProgressRead
            {
                Outcome = ProgressOutcome.Read,
                Conditions = shown.Values.SelectMany(ofTheBatch => ofTheBatch).GroupBy(count => count.Key).ToDictionary(sum => sum.Key, sum => sum.Sum(count => count.Value)),
                ConditionsByBatch = shown,
                Batches = batchId is null ? batches.ToDictionary(count => Enum.Parse<BatchState>(count.Key, ignoreCase: true), count => count.Value) : [],
                PublishedAt = at,
                Campaign = campaign?.Campaign,
            };
        }
    }

    private static Published PublishedOf(NpgsqlDataReader row) =>
        new(row.IsDBNull(0) ? null : row.GetInt64(0), row.IsDBNull(1) ? null : row.GetInt64(1), [.. row.GetFieldValue<int[]>(2).Select(part => (long)part)], row.GetFieldValue<DateTimeOffset>(3));

    /// <summary>What publishes: a batch or a campaign of the domain, never both.</summary>
    private sealed record Subject(int DomainId, long? Batch, long? Campaign);

    /// <summary>The counts a batch or a campaign last published, in the order of its parts, and when.</summary>
    private sealed record Published(long? Batch, long? Campaign, IReadOnlyList<long> Parts, DateTimeOffset At);
}
