using Core.Ingestion.Contracts.Measuring;
using Core.Persistence.Content;
using Core.Persistence.Content.Measuring;
using Core.Persistence.Content.Opinions;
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
/// The counts of a domain, read under the grant in force of the person and recorded in the chain in the same transaction, which names the grant and never a count: aggregates over the
/// tables of content, with no column of text. Without a grant nothing is read nor recorded; a count the chain did not record is not given. The counts of the campaign are the ones last
/// published: it publishes the counts of the reading only when each part stayed the same or changed by the limit (0088), so that two readings apart never give back a count hidden.
/// </summary>
public sealed class ProgressCounts
{
    // One reading publishes at a time in a domain, so that two never replace the same counts from the same last ones; a measurement takes the turn too, to keep what was told.
    internal const string Turn = "SELECT pg_advisory_xact_lock(hashtext('published_count:' || @domain))";
    private const NpgsqlDbType IntegerArray = (NpgsqlDbType)((int)NpgsqlDbType.Array + (int)NpgsqlDbType.Integer);

    private readonly NpgsqlDataSource dataSource;
    private readonly CampaignTelling? telling;

    /// <summary>The counts are read through the data source built with the application's credential, and recorded in the chain of the same source.</summary>
    /// <param name="dataSource">The source of the connections.</param>
    /// <param name="telling">What the agreement tells of the measurements of the campaign and what its opinions told, which the counts of it sit beside; none where no screen tells them.</param>
    public ProgressCounts(NpgsqlDataSource dataSource, CampaignTelling? telling = null)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        this.dataSource = dataSource;
        this.telling = telling;
    }

    /// <summary>The counts of the domain.</summary>
    /// <param name="personId">The person who reads.</param>
    /// <param name="domainId">The domain of work.</param>
    /// <param name="limit">The limit of the small slice the domain declares, which a part of the campaign must change by before its count is replaced.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public Task<ProgressRead> ReadAsync(long personId, int domainId, int limit, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(personId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(domainId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        return RecordedAsync(personId, domainId, limit, cancellationToken);
    }

    /// <summary>The campaign as the progress tells it, published again first when it may be: another screen that counts the same items starts from it. The person stays declared.</summary>
    /// <param name="scope">The transaction of the other screen.</param>
    /// <param name="personId">The person who reads.</param>
    /// <param name="domainId">The domain of work.</param>
    /// <param name="limit">The limit of the small slice the domain declares.</param>
    /// <param name="giving">The opinion about to be given if the progress publishes the counts it is handed, which it then weighs too.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    internal async Task<ToldCampaign?> TellCampaignAsync(
        CustodyScope scope, long personId, int domainId, int limit, Func<ToldCampaign, KeptOpinion> giving, CancellationToken cancellationToken)
    {
        _ = await ScalarAsync(scope, (Turn, [new("domain", NpgsqlDbType.Integer, domainId)]), cancellationToken).ConfigureAwait(false);
        var published = await RowsAsync(scope, ContentQueries.ReadPublishedCounts, [], PublishedOf, cancellationToken).ConfigureAwait(false);
        return (await CampaignAsync(scope, personId, domainId, published, limit, giving, cancellationToken).ConfigureAwait(false))?.Counts;
    }

    /// <summary>The reading, or none when the chain is already broken: publishing writes to the content, which the broken chain refuses before the record is even tried.</summary>
    private async Task<ProgressRead> RecordedAsync(long personId, int domainId, int limit, CancellationToken cancellationToken)
    {
        try
        {
            return await ReadingAsync(personId, domainId, limit, cancellationToken).ConfigureAwait(false);
        }
        catch (PostgresException failed) when (failed.SqlState == CustodyStatements.ChainBrokenSqlState)
        {
            return new ProgressRead { Outcome = ProgressOutcome.NotRecorded };
        }
    }

    private static async Task<Published> KeepAsync(CustodyScope scope, int domainId, Published counts, CancellationToken cancellationToken)
    {
        Bound[] values =
        [
            new("domain", NpgsqlDbType.Integer, domainId), new("campaign", NpgsqlDbType.Bigint, counts.Campaign),
            new("parts", IntegerArray, counts.Parts.Select(part => checked((int)part)).ToArray()), new("told", IntegerArray, counts.Told is null ? null : ToldCampaign.Kept(counts.Told)),
        ];
        var at = await RowsAsync(scope, ContentQueries.InsertPublishedCount, values, row => row.GetFieldValue<DateTimeOffset>(0), cancellationToken).ConfigureAwait(false);
        return counts with { At = at.Single() };
    }

    /// <summary>Where the campaign is now: of its items that still have their text, how far their reading went. Read by the system, since an annotation of another is hidden from a person.</summary>
    internal static async Task<ToldCampaign> StateAsync(CustodyScope scope, long campaign, CancellationToken cancellationToken)
    {
        Bound[] asked = [new("campaign", NpgsqlDbType.Bigint, campaign), new("annotation", NpgsqlDbType.Text, PersonFunctions.Annotation)];
        var read = await RowsAsync(scope, ContentQueries.ReadCampaignAdvance, asked, row => new ToldCampaign(row.GetInt32(0), row.GetInt32(1), row.GetInt32(2), row.GetInt32(3)), cancellationToken).ConfigureAwait(false);
        return read.SingleOrDefault(new ToldCampaign(0, 0, 0, 0));
    }

    /// <summary>The campaign open in the domain or, with none open, the last one closed, with the counts it last published; its counts are of the system, and published by the person.</summary>
    private async Task<ProgressCampaign?> CampaignAsync(
        CustodyScope scope, long personId, int domainId, IReadOnlyList<Published> published, int limit, Func<ToldCampaign, KeptOpinion>? giving, CancellationToken cancellationToken)
    {
        await ContentTransaction.DeclareInScopeAsync(scope, ContentActor.Of(SystemWork.Assignment), domainId, cancellationToken).ConfigureAwait(false);
        var latest = await RowsAsync(scope, ContentQueries.ReadLatestCampaign, [], row => (Id: row.GetInt64(0), Number: row.GetInt32(1), Pair: row.GetInt32(4), Open: row.IsDBNull(14)), cancellationToken)
            .ConfigureAwait(false);
        if (latest is not [var opened])
        {
            await ContentTransaction.DeclareInScopeAsync(scope, ContentActor.Person(personId), domainId, cancellationToken).ConfigureAwait(false);
            return null;
        }

        var last = published.FirstOrDefault(row => row.Campaign == opened.Id);
        var next = await NextAsync(scope, opened.Id, last, new SmallGroups(opened.Pair == 100, limit), giving, cancellationToken).ConfigureAwait(false);
        await ContentTransaction.DeclareInScopeAsync(scope, ContentActor.Person(personId), domainId, cancellationToken).ConfigureAwait(false);
        var kept = next.At == default ? await KeepAsync(scope, domainId, next, cancellationToken).ConfigureAwait(false) : next;
        var counts = kept.Told!.First();
        return new ProgressCampaign(opened.Number, opened.Open, counts with { Told = counts.Told & ProgressCut.Sizable(counts, limit), Fallen = counts.SaysFell }, kept.At);
    }

    /// <summary>What the campaign publishes: the last counts when the ones of now may not replace them, and what is told of the counts published, chosen once for each publication.</summary>
    private async Task<Published> NextAsync(CustodyScope scope, long campaign, Published? last, SmallGroups groups, Func<ToldCampaign, KeptOpinion>? giving, CancellationToken cancellationToken)
    {
        var state = await StateAsync(scope, campaign, cancellationToken).ConfigureAwait(false);
        var current = CampaignParts.Of(state.Decided, state.Waiting, state.Twice, state.Items);
        var publishes = SuccessiveCountsRule.Publishes(last?.Parts, current, groups.Limit);
        if (!publishes && last!.Told is not null)
        {
            return last;
        }

        var kept = await RowsAsync(scope, ContentQueries.ReadMeasurements, [new("campaign", NpgsqlDbType.Bigint, campaign)], Measurements.MeasurementOf, cancellationToken).ConfigureAwait(false);
        var given = await ReadinessOpinions.GivenAsync(scope, campaign, cancellationToken).ConfigureAwait(false);
        var before = last?.Told?.First();
        var now = publishes ? state : CampaignParts.Read(last!.Parts);
        if (giving is not null)
        {
            given.Add(giving(now));
        }

        now = now.After(last?.Told ?? []);
        now = now with { Told = ProgressCut.Of(now, before, telling?.Invoke(kept, given, now, groups.Limit) ?? [], groups) };
        return new Published(campaign, publishes ? current : last!.Parts, default) { Told = before is null ? [now] : [now, before] };
    }

    private async Task<ProgressRead> ReadingAsync(long personId, int domainId, int limit, CancellationToken cancellationToken)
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
            var batches = await RowsAsync(scope, ContentQueries.ReadBatchStateCounts, [], row => (State: Enum.Parse<BatchState>(row.GetString(0), ignoreCase: true), Count: row.GetInt64(1)), cancellationToken)
                .ConfigureAwait(false);
            var published = await RowsAsync(scope, ContentQueries.ReadPublishedCounts, [], PublishedOf, cancellationToken).ConfigureAwait(false);
            var campaign = await CampaignAsync(scope, personId, domainId, published, limit, giving: null, cancellationToken).ConfigureAwait(false);

            // The record commits with the reading or neither stays: a refusal of the chain rolls the reading back, and the counts it published with it.
            var recorded = await CustodyAppend.AppendAsync(scope, CustodyEvent.MetricsRead(personId, domainId, grant), cancellationToken).ConfigureAwait(false);
            if ((await CustodyAppend.CommitIfAppendedAsync(scope, recorded, cancellationToken).ConfigureAwait(false)).Outcome != CustodyOutcome.Appended)
            {
                return new ProgressRead { Outcome = ProgressOutcome.NotRecorded };
            }

            return new ProgressRead { Outcome = ProgressOutcome.Read, Batches = batches.ToDictionary(count => count.State, count => count.Count), Campaign = campaign };
        }
    }

    private static Published PublishedOf(NpgsqlDataReader row) =>
        new(row.GetInt64(0), [.. row.GetFieldValue<int[]>(1).Select(part => (long)part)], row.GetFieldValue<DateTimeOffset>(2))
        {
            Told = row.IsDBNull(3) ? null : ToldCampaign.Read(row.GetFieldValue<int[]>(3)),
        };

    /// <summary>The counts a campaign last published, in the order of its parts, and when.</summary>
    private sealed record Published(long Campaign, IReadOnlyList<long> Parts, DateTimeOffset At)
    {
        /// <summary>The counts told and then the ones of the publication before; none of a publication that did not keep them.</summary>
        public IReadOnlyCollection<ToldCampaign>? Told { get; init; }
    }
}
