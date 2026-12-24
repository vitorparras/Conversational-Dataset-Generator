using Core.Ingestion.Contracts.Measuring;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Opinions;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Domains;
using Core.Persistence.Ingestion;
using Npgsql;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Content.Measuring;

/// <summary>
/// The measurements of the campaigns: measures one over its original independent readings, keeps the numbers with the base they were made over, and reads what was kept. A measurement too close to
/// the last one is refused while the campaign is open, since the two together would tell what the limit of the small slice hides. Once it is closed nothing more
/// is read, and the whole base is always measured.
/// </summary>
public sealed class Measurements
{
    private const NpgsqlDbType IntegerArray = (NpgsqlDbType)((int)NpgsqlDbType.Array + (int)NpgsqlDbType.Integer);
    private const string Every = "every";
    private const string Once = "once";
    private readonly NpgsqlDataSource dataSource;
    private readonly RetryPlan plan;
    private readonly CampaignMeasuring measuring;
    private readonly CampaignTelling telling;

    /// <summary>The measurements over the source with the credential of the application.</summary>
    /// <param name="dataSource">The source of the connections.</param>
    /// <param name="time">The clock the pause before another attempt is measured by.</param>
    /// <param name="measuring">The arithmetic of the agreement.</param>
    /// <param name="telling">What the opinions tell, which a measurement keeps to be weighed with.</param>
    public Measurements(NpgsqlDataSource dataSource, TimeProvider time, CampaignMeasuring measuring, CampaignTelling telling)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(measuring);
        ArgumentNullException.ThrowIfNull(telling);
        this.dataSource = dataSource;
        this.measuring = measuring;
        this.telling = telling;
        plan = RetryPlan.OfTheChain(time);
    }

    /// <summary>Measures the campaign and keeps the result with its event, or says why nothing was kept.</summary>
    /// <param name="act">Who measures, and where.</param>
    /// <param name="request">What is measured.</param>
    /// <param name="cancellationToken">Cancels the measuring.</param>
    public Task<MeasurementResult> MeasureAsync(CampaignAct act, MeasurementRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(act);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.Limit);
        return request.Campaigns.Distinct().ToList() switch
        {
            [] => Task.FromResult(new MeasurementResult(MeasurementOutcome.NotFound)),
            [var campaign] => ConflictRetry.RunAsync(
                () => OnceAsync(act, request, campaign, cancellationToken), result => result.Refusal?.Outcome == CustodyOutcome.Conflict, plan, cancellationToken),
            _ => Task.FromResult(new MeasurementResult(MeasurementOutcome.SeveralCampaigns)),
        };
    }

    /// <summary>The measurements kept of the campaign, read by who evaluates the domain; the reading enters the chain with them, or nothing is handed over.</summary>
    /// <param name="act">Who asks, and where.</param>
    /// <param name="campaign">The campaign.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public Task<MeasurementSeries> OfCampaignAsync(CampaignAct act, long campaign, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(act);
        return ConflictRetry.RunAsync(() => SeriesAsync(act, campaign, cancellationToken), series => series.Refusal?.Outcome == CustodyOutcome.Conflict, plan, cancellationToken);
    }

    /// <summary>Whether the last measurement of the campaign is of its readings as they are; false before the first. Read by the system.</summary>
    internal static async Task<bool> IsOfTheReadingsAsync(CustodyScope scope, long campaign, CampaignMeasuring measuring, CancellationToken cancellationToken) =>
        await MaterialAsync(scope, new MeasurementRequest([campaign], EveryReplicated: false, Limit: 1), campaign, cancellationToken).ConfigureAwait(false) is { } material
            && await LastAsync(scope, material, cancellationToken).ConfigureAwait(false) is { } last
            && last.BaseDigest == measuring(material.Readings).BaseDigest;

    private static Bound Of(long campaign) => new("campaign", NpgsqlDbType.Bigint, campaign);

    private static bool IsTooClose(LastMeasurement last, MeasuredCampaign measured, bool closed, int limit) =>
        last.BaseDigest == measured.BaseDigest
            ? last.CountedThatWay
            : !closed && !SuccessiveCountsRule.Replaces([.. last.Parts.Select(part => (long)part)], [.. measured.Parts.Select(part => (long)part)], limit);

    /// <summary>Declares the person and answers their grant in force; none when they do not evaluate the domain.</summary>
    private static async Task<long?> GrantAsync(CustodyScope scope, CampaignAct act, CancellationToken cancellationToken)
    {
        await ContentTransaction.DeclareInScopeAsync(scope, ContentActor.Person(act.PersonId), act.DomainId, cancellationToken).ConfigureAwait(false);
        var grant = await DomainGrantRegistry.InForceAsync(scope.CreateCommand, act.PersonId, act.DomainId, cancellationToken).ConfigureAwait(false);
        return await DomainFunction.IsEvaluationAsync(scope, act.PersonId, act.DomainId, cancellationToken).ConfigureAwait(false) ? grant : null;
    }

    private static async Task<long> KeepAsync(CustodyScope scope, CampaignAct act, Material material, MeasuredCampaign measured, MeasurementSurroundings beside, CancellationToken cancellationToken)
    {
        Bound[] values =
        [
            new("domain", NpgsqlDbType.Integer, act.DomainId),
            Of(material.Campaign),
            new("replicated", NpgsqlDbType.Text, material.Readings.EveryReplicated ? Every : Once),
            new("places", NpgsqlDbType.Integer, measured.DecimalPlaces),
            new("later", NpgsqlDbType.Integer, material.LaterReadings),
            new("spans", NpgsqlDbType.Integer, material.SpanReadings),
            new("results", NpgsqlDbType.Text, measured.Results),
            new("digest", NpgsqlDbType.Text, measured.BaseDigest),
            new("parts", IntegerArray, measured.Parts.ToArray()),
            new("person", NpgsqlDbType.Bigint, act.PersonId),
            new("twice", NpgsqlDbType.Integer, (int?)TwiceOf(beside.Others)), new("beside", IntegerArray, beside.Kept()),
        ];
        return (long)(await ScalarAsync(scope, (ContentQueries.InsertMeasurement, values), cancellationToken).ConfigureAwait(false))!;
    }

    private static async Task<Material?> MaterialAsync(CustodyScope scope, MeasurementRequest request, long campaign, CancellationToken cancellationToken)
    {
        var measured = await RowsAsync(
            scope,
            ContentQueries.ReadMeasuredCampaign,
            [Of(campaign)],
            row => (Suggestion: row.GetBoolean(0), AxisValues: LinesOf(row, 1), Later: row.GetInt32(2), Spans: row.GetInt32(3), Categories: LinesOf(row, 4), Counted: new CountedInDivergence(row.GetBoolean(5), row.GetBoolean(6), row.GetBoolean(7)), Closed: row.GetBoolean(8)),
            cancellationToken).ConfigureAwait(false);
        if (measured is not [var declared])
        {
            return null;
        }

        var readings = await RowsAsync(scope, ContentQueries.ReadCampaignReadings, [Of(campaign)], ReadingOf, cancellationToken).ConfigureAwait(false);
        var returning = await RowsAsync(scope, ContentQueries.ReadReturning, [Of(campaign)], row => (Person: row.GetString(0), Items: row.GetInt32(1)), cancellationToken).ConfigureAwait(false);
        var measurable = new CampaignReadings(readings, declared.AxisValues, declared.Suggestion, request.EveryReplicated)
        {
            Returning = returning.ToDictionary(drawn => drawn.Person, drawn => drawn.Items, StringComparer.Ordinal),
            Categories = [.. declared.Categories.Select(written => written[(written.LastIndexOf('/') + 1)..])],
            Counted = declared.Counted,
        };
        return new Material(campaign, measurable, declared.Later, declared.Spans, declared.Closed);
    }

    private static async Task<LastMeasurement?> LastAsync(CustodyScope scope, Material material, CancellationToken cancellationToken)
    {
        Bound[] values = [Of(material.Campaign), new("replicated", NpgsqlDbType.Text, material.Readings.EveryReplicated ? Every : Once)];
        return (await RowsAsync(
            scope, ContentQueries.ReadLastMeasurement, values, row => new LastMeasurement(row.GetFieldValue<int[]>(0), row.GetString(1), row.GetBoolean(2)), cancellationToken)
            .ConfigureAwait(false)).SingleOrDefault();
    }

    private static string[] LinesOf(NpgsqlDataReader row, int column) => row.IsDBNull(column) ? [] : row.GetString(column).Split('\n');

    private static CampaignReading ReadingOf(NpgsqlDataReader row) => new(row.IsDBNull(0) ? null : row.GetInt64(0), row.GetString(1), row.GetString(2))
    {
        Categories = LinesOf(row, 3),
        Principal = row.IsDBNull(4) ? null : row.GetString(4),
        PrincipalDerived = !row.IsDBNull(5) && row.GetBoolean(5),
        AxisValues = LinesOf(row, 6),
        FirstOccurrence = row.IsDBNull(7) ? null : row.GetInt64(7),
        SecondPass = row.GetBoolean(8),
    };

    private static NumberedCampaign NumberedOf(NpgsqlDataReader row) => new(row.GetInt64(0), row.GetInt32(1))
    {
        DomainId = row.GetInt32(2),
        TaxonomyVersion = row.GetString(3),
        Unit = row.GetString(4),
        Credit = row.GetString(5),
        Distance = row.GetString(6),
        Suggestion = row.GetBoolean(7),
    };

    internal static Measurement MeasurementOf(NpgsqlDataReader row)
    {
        var declared = new MeasurementBase
        {
            DomainId = row.GetInt32(1),
            CampaignId = row.GetInt64(2),
            TaxonomyVersion = row.GetString(3),
            Unit = row.GetString(4),
            EveryReplicated = row.GetBoolean(5),
            Credit = row.GetString(6),
            Distance = row.GetString(7),
            Suggestion = row.GetBoolean(8),
            DecimalPlaces = row.GetInt32(9),
        };
        return new Measurement(row.GetInt64(0), declared)
        {
            Items = row.GetInt32(10),
            Pairable = row.GetInt32(11),
            LaterReadings = row.GetInt32(12),
            SpanReadings = row.GetInt32(13),
            Results = row.GetString(14),
            BaseDigest = row.GetString(15),
            MeasuredAt = row.GetFieldValue<DateTimeOffset>(16),
            ReadTwice = row.IsDBNull(17) ? null : row.GetInt32(17),
            Beside = row.IsDBNull(18) ? null : MeasurementSurroundings.Read(row.GetFieldValue<int[]>(18)),
            EveryoneTwice = row.GetBoolean(19),
        };
    }

    private async Task<MeasurementResult> OnceAsync(CampaignAct act, MeasurementRequest request, long campaign, CancellationToken cancellationToken)
    {
        var unwritten = MeasurementOutcome.NotEvaluation;
        var recorded = await AppendedAsync(
            async scope =>
            {
                if (await GrantAsync(scope, act, cancellationToken).ConfigureAwait(false) is not { } grant)
                {
                    return null;
                }

                // The system reads, since an annotation of another is hidden from a person, and the person keeps the measurement.
                await ContentTransaction.DeclareInScopeAsync(scope, ContentActor.Of(SystemWork.Assignment), act.DomainId, cancellationToken).ConfigureAwait(false);
                if (await MaterialAsync(scope, request, campaign, cancellationToken).ConfigureAwait(false) is not { } material)
                {
                    unwritten = MeasurementOutcome.NotFound;
                    return null;
                }

                var measured = measuring(material.Readings);
                if (await LastAsync(scope, material, cancellationToken).ConfigureAwait(false) is { } last && IsTooClose(last, measured, material.Closed, request.Limit))
                {
                    unwritten = MeasurementOutcome.TooCloseToTheLast;
                    return null;
                }

                var state = await ProgressCounts.StateAsync(scope, campaign, cancellationToken).ConfigureAwait(false);
                var progress = await ToldAsync(scope, act.DomainId, campaign, cancellationToken).ConfigureAwait(false);
                var opinions = telling([], await ReadinessOpinions.GivenAsync(scope, campaign, cancellationToken).ConfigureAwait(false), state, request.Limit);
                var beside = new MeasurementSurroundings(measured.Diverged, state, [.. progress, .. opinions.Select(screen => screen.At)]);
                await ContentTransaction.DeclareInScopeAsync(scope, ContentActor.Person(act.PersonId), act.DomainId, cancellationToken).ConfigureAwait(false);
                return CustodyEvent.MeasurementRecorded(act.PersonId, await KeepAsync(scope, act, material, measured, beside, cancellationToken).ConfigureAwait(false), grant);
            },
            cancellationToken).ConfigureAwait(false);
        return recorded switch
        {
            null => new MeasurementResult(unwritten),
            { Outcome: CustodyOutcome.Appended } => new MeasurementResult(MeasurementOutcome.Kept),
            _ => new MeasurementResult(MeasurementOutcome.NotRecorded) { Refusal = recorded },
        };
    }

    private static long? TwiceOf(IReadOnlyList<ToldCampaign> progress) => progress is [var last, ..] ? last.Shown(CampaignNumbers.Twice, last.Twice) : null;

    /// <summary>
    /// What the progress is telling, the last publication first; empty when it never opened. A progress being read is waited for: its event, in the chain meanwhile, refuses this act, which starts over
    /// and sees what was told.
    /// </summary>
    internal static async Task<IReadOnlyList<ToldCampaign>> ToldAsync(CustodyScope scope, int domainId, long campaign, CancellationToken cancellationToken)
    {
        _ = await ScalarAsync(scope, (ProgressCounts.Turn, [new("domain", NpgsqlDbType.Integer, domainId)]), cancellationToken).ConfigureAwait(false);
        var told = await RowsAsync(scope, ContentQueries.ReadPublishedTold, [Of(campaign)], row => row.GetFieldValue<int[]>(0), cancellationToken).ConfigureAwait(false);
        return ToldCampaign.Read(told.SingleOrDefault([]));
    }

    private async Task<MeasurementSeries> SeriesAsync(CampaignAct act, long campaign, CancellationToken cancellationToken)
    {
        var unread = SeriesOutcome.NotEvaluation;
        List<Measurement> kept = [];
        long? readTwice = null;
        List<NumberedCampaign> campaigns = [];
        var recorded = await AppendedAsync(
            async scope =>
            {
                if (await GrantAsync(scope, act, cancellationToken).ConfigureAwait(false) is not { } grant)
                {
                    return null;
                }

                campaigns = await RowsAsync(scope, ContentQueries.ReadCampaignAndTheOneBefore, [Of(campaign)], NumberedOf, cancellationToken).ConfigureAwait(false);
                if (campaigns.Count == 0)
                {
                    unread = SeriesOutcome.NotFound;
                    return null;
                }

                kept = await RowsAsync(scope, ContentQueries.ReadMeasurements, [Of(campaign)], MeasurementOf, cancellationToken).ConfigureAwait(false);

                // The count the progress tells, never one of now: beside it, that would give back the few read since (0088).
                readTwice = kept.Count == 0 ? TwiceOf(await ToldAsync(scope, act.DomainId, campaign, cancellationToken).ConfigureAwait(false)) : null;
                return CustodyEvent.MeasurementsRead(act.PersonId, act.DomainId, grant, campaign);
            },
            cancellationToken).ConfigureAwait(false);
        return recorded switch
        {
            null => new MeasurementSeries(unread),
            { Outcome: CustodyOutcome.Appended } => new MeasurementSeries(SeriesOutcome.Read) { Measurements = kept, Campaign = campaigns[0], Before = campaigns.ElementAtOrDefault(1), ReadTwice = readTwice },
            _ => new MeasurementSeries(SeriesOutcome.NotRecorded) { Refusal = recorded },
        };
    }

    /// <summary>Appends what the act answers in the transaction of the act; a chain already broken is a refusal like the others.</summary>
    private async Task<CustodyResult?> AppendedAsync(Func<CustodyScope, Task<CustodyEvent?>> act, CancellationToken cancellationToken)
    {
        try
        {
            return await CustodyTransaction.AppendAfterAsync(dataSource, act, cancellationToken).ConfigureAwait(false);
        }
        catch (PostgresException failed) when (failed.SqlState == CustodyStatements.ChainBrokenSqlState)
        {
            return CustodyRefusals.ChainBroken();
        }
    }

    private sealed record LastMeasurement(IReadOnlyList<int> Parts, string BaseDigest, bool CountedThatWay);

    private sealed record Material(long Campaign, CampaignReadings Readings, int LaterReadings, int SpanReadings, bool Closed);
}
