using Core.Persistence.Content.Assigning;
using Core.Persistence.Content.Reversal;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Custody.Chain.Append;
using Core.Persistence.Domains;
using Core.Platform.Text;
using Npgsql;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Content.Reporting;

/// <summary>
/// The queue of the reports of personal data: who annotates, or approved the export it was found in, puts a span there with a motive, and someone else who curates the domain decides it once. Each step is written with its event in one
/// serializable transaction, again after a pause while it conflicts with another (see <see cref="RetryPlan.OfTheChain" />). Nothing here reads or changes the text.
/// </summary>
public sealed class PersonalDataReports
{
    private readonly NpgsqlDataSource dataSource;
    private readonly RetryPlan plan;

    /// <summary>The reports over the database, pausing on the clock given between two tries.</summary>
    /// <param name="dataSource">The source of the connections, with the application's credential.</param>
    /// <param name="time">The clock on which a write that conflicted pauses before it runs again.</param>
    public PersonalDataReports(NpgsqlDataSource dataSource, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentNullException.ThrowIfNull(time);
        this.dataSource = dataSource;
        plan = RetryPlan.OfTheChain(time);
    }

    /// <summary>Puts every span in the queue, each a report of its own with its event, or none of them.</summary>
    /// <param name="request">The spans, who reports them and why.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    public async Task<ReportOutcome> RecordAsync(ReportRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        try
        {
            return await WritingAsync(
                new Writer(request.PersonId, request.DomainId), scope => RecordInAsync(scope, request, cancellationToken), ReportOutcome.NotRecorded, cancellationToken).ConfigureAwait(false);
        }
        catch (PostgresException failed) when (failed.ConstraintName == "personal_data_report_by_who_annotates")
        {
            return ReportOutcome.WithoutGrant;
        }
    }

    /// <summary>Closes an open report as not being personal data; the item stays as it is.</summary>
    /// <param name="personId">Who decides, who curates the domain.</param>
    /// <param name="domainId">The domain of the report.</param>
    /// <param name="reportId">The report.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    public Task<ReportDecisionOutcome> RejectAsync(long personId, int domainId, long reportId, CancellationToken cancellationToken)
    {
        var writer = new Writer(personId, domainId);
        return WritingAsync(writer, scope => RejectInAsync(scope, writer, reportId, cancellationToken), ReportDecisionOutcome.NotRecorded, cancellationToken);
    }

    /// <summary>The reports in the state given, the oldest first.</summary>
    /// <param name="reader">Who reads.</param>
    /// <param name="domainId">The domain of the reports.</param>
    /// <param name="page">The state, how many to bring and how many to skip.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public Task<IReadOnlyList<PersonalDataReport>> PageAsync(ContentActor reader, int domainId, ReportPage page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        Bound[] values =
        [
            new("state", NpgsqlDbType.Text, ReportNames.Of(page.State)), new("take", NpgsqlDbType.Integer, page.Take), new("skip", NpgsqlDbType.Integer, page.Skip),
        ];
        return ReadingAsync(reader, domainId, (ContentQueries.ReadPersonalDataReports, values), RowOf, cancellationToken);
    }

    /// <summary>The report asked for; none when the domain does not hold it or the reader does not reach it.</summary>
    /// <param name="reader">Who reads.</param>
    /// <param name="domainId">The domain of the report.</param>
    /// <param name="reportId">The report.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<PersonalDataReport?> FindAsync(ContentActor reader, int domainId, long reportId, CancellationToken cancellationToken) =>
        (await ReadingAsync(reader, domainId, (ContentQueries.ReadPersonalDataReport, [IdOf(reportId)]), RowOf, cancellationToken).ConfigureAwait(false)).SingleOrDefault();

    /// <summary>How many reports of the domain stand in each state.</summary>
    /// <param name="reader">Who reads.</param>
    /// <param name="domainId">The domain of the reports.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<ReportCounts> CountAsync(ContentActor reader, int domainId, CancellationToken cancellationToken)
    {
        var rows = await ReadingAsync(
            reader, domainId, (ContentQueries.ReadPersonalDataReportCounts, []), row => KeyValuePair.Create(ReportNames.StateOf(row.GetString(0)), row.GetInt64(1)), cancellationToken)
            .ConfigureAwait(false);
        var counts = rows.ToDictionary();
        return new(counts.GetValueOrDefault(ReportState.Open), counts.GetValueOrDefault(ReportState.Confirmed), counts.GetValueOrDefault(ReportState.Rejected));
    }

    /// <summary>How many reports of the domain were confirmed, by motive; a motive none has is not there.</summary>
    /// <param name="reader">Who reads.</param>
    /// <param name="domainId">The domain of the reports.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<IReadOnlyDictionary<ReportMotive, long>> CountConfirmedAsync(ContentActor reader, int domainId, CancellationToken cancellationToken) =>
        (await ReadingAsync(
            reader, domainId, (ContentQueries.ReadConfirmedReportCounts, []), row => KeyValuePair.Create(ReportNames.MotiveOf(row.GetString(0)), row.GetInt64(1)), cancellationToken)
            .ConfigureAwait(false)).ToDictionary();

    private static async Task<(ReportOutcome Outcome, CustodyResult? Refused)> RecordInAsync(CustodyScope scope, ReportRequest request, CancellationToken cancellationToken)
    {
        // The transaction reads one snapshot, so the grant found here is the one the policy and the trigger of the insert find.
        var annotates = await DomainFunction.IsAnnotationAsync(scope, request.PersonId, request.DomainId, cancellationToken).ConfigureAwait(false);
        if (!annotates && !await DomainFunction.IsCurationAsync(scope, request.PersonId, request.DomainId, cancellationToken).ConfigureAwait(false))
        {
            return (ReportOutcome.WithoutGrant, null);
        }

        foreach (var span in request.Spans)
        {
            if (await RefusalOfAsync(scope, annotates ? request.PersonId : null, span, cancellationToken).ConfigureAwait(false) is { } refused)
            {
                return (refused, null);
            }

            var written = await ScalarAsync(scope, (ContentQueries.InsertPersonalDataReport, ValuesOf(request, span)), cancellationToken).ConfigureAwait(false);
            if (written is not long report)
            {
                continue;
            }

            var chain = await CustodyAppend.AppendAsync(scope, CustodyEvent.ReportRecorded(request.PersonId, report, span.ItemId), cancellationToken).ConfigureAwait(false);
            if (chain.Outcome != CustodyOutcome.Appended)
            {
                return (ReportOutcome.NotRecorded, chain);
            }
        }

        await scope.CommitAsync(cancellationToken).ConfigureAwait(false);
        return (ReportOutcome.Recorded, null);
    }

    /// <summary>Why the span is not reported, read in the transaction that writes: who annotates has no item of its material any more, or its text is not the one shown. Who curates has no material: the trigger of the insert asks for the finding.</summary>
    private static async Task<ReportOutcome?> RefusalOfAsync(CustodyScope scope, long? annotator, AnnotationSupport span, CancellationToken cancellationToken)
    {
        if (annotator is { } person && await ScalarAsync(
            scope,
            (ContentQueries.ReadItemsReached, [new("person", NpgsqlDbType.Bigint, person), new("items", AssignmentWriting.IdentifierArray, new[] { span.ItemId })]),
            cancellationToken).ConfigureAwait(false) is null)
        {
            return ReportOutcome.ItemNotFound;
        }

        var clearance = await ScalarAsync(scope, (ContentQueries.ReadItemClearance, [IdOf(span.ItemId)]), cancellationToken).ConfigureAwait(false);
        return clearance is long current && current == span.Clearance ? null : ReportOutcome.TextChanged;
    }

    private static async Task<(ReportDecisionOutcome Outcome, CustodyResult? Refused)> RejectInAsync(
        CustodyScope scope, Writer writer, long reportId, CancellationToken cancellationToken)
    {
        if (!await DomainFunction.IsCurationAsync(scope, writer.PersonId, writer.DomainId, cancellationToken).ConfigureAwait(false))
        {
            return (ReportDecisionOutcome.NotFound, null);
        }

        Bound[] values = [IdOf(reportId), new("person", NpgsqlDbType.Bigint, writer.PersonId), new("state", NpgsqlDbType.Text, ReportNames.Of(ReportState.Rejected))];
        if (await ScalarAsync(scope, (ContentQueries.ClosePersonalDataReport, values), cancellationToken).ConfigureAwait(false) is not long item)
        {
            var held = await RowsAsync(scope, ContentQueries.ReadPersonalDataReport, [IdOf(reportId)], RowOf, cancellationToken).ConfigureAwait(false);
            return (held switch { [] => ReportDecisionOutcome.NotFound, [{ State: ReportState.Open }] => ReportDecisionOutcome.OwnReport, _ => ReportDecisionOutcome.AlreadyDecided }, null);
        }

        var chain = await CustodyAppend.AppendAsync(scope, CustodyEvent.ReportRejected(writer.PersonId, reportId, item), cancellationToken).ConfigureAwait(false);
        if (chain.Outcome != CustodyOutcome.Appended)
        {
            return (ReportDecisionOutcome.NotRecorded, chain);
        }

        await scope.CommitAsync(cancellationToken).ConfigureAwait(false);
        return (ReportDecisionOutcome.Decided, null);
    }

    private static Bound[] ValuesOf(ReportRequest request, AnnotationSupport span) =>
    [
        new("domain", NpgsqlDbType.Integer, request.DomainId), new("person", NpgsqlDbType.Bigint, request.PersonId), new("motive", NpgsqlDbType.Text, ReportNames.Of(request.Motive)),
        new("item", NpgsqlDbType.Bigint, span.ItemId), new("start", NpgsqlDbType.Integer, span.Start), new("end", NpgsqlDbType.Integer, span.End),
        new("unit", NpgsqlDbType.Text, OffsetUnit.CodePoint), new("clearance", NpgsqlDbType.Bigint, span.Clearance),
    ];

    private static Bound IdOf(long id) => new("id", NpgsqlDbType.Bigint, id);

    internal static PersonalDataReport RowOf(NpgsqlDataReader row) =>
        new(row.GetInt64(0), row.GetInt64(1), row.GetInt32(2), row.GetInt32(3), ReportNames.MotiveOf(row.GetString(4)), row.GetFieldValue<DateTimeOffset>(5), ReportNames.StateOf(row.GetString(6)))
        {
            DecidedBy = row.IsDBNull(7) ? null : row.GetString(7),
            DecidedAt = row.IsDBNull(8) ? null : row.GetFieldValue<DateTimeOffset>(8),
            SameText = row.GetBoolean(9),
            ReportedBy = row.GetInt64(10),
        };

    private async Task<IReadOnlyList<T>> ReadingAsync<T>(
        ContentActor reader, int domainId, (string Statement, Bound[] Values) query, Func<NpgsqlDataReader, T> read, CancellationToken cancellationToken)
    {
        var transaction = await ContentTransaction.BeginAsync(dataSource, reader, domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            return await RowsAsync(transaction.AsCustodyScope(), query.Statement, query.Values, read, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Runs the writing, which commits what it did, in the name of the person; what it answers when the chain refused its event is the outcome given.</summary>
    private async Task<T> WritingAsync<T>(Writer writer, Func<CustodyScope, Task<(T Outcome, CustodyResult? Refused)>> write, T unrecorded, CancellationToken cancellationToken)
    {
        var outcome = unrecorded;
        var refused = await ConflictRetry.RunAsync(OnceAsync, chain => chain?.Outcome == CustodyOutcome.Conflict, plan, cancellationToken).ConfigureAwait(false);
        return refused is null ? outcome : unrecorded;

        async Task<CustodyResult?> OnceAsync()
        {
            try
            {
                return await CustodyTransaction.RunAsync(
                    dataSource,
                    async scope =>
                    {
                        await ContentTransaction.DeclareInScopeAsync(scope, ContentActor.Person(writer.PersonId), writer.DomainId, cancellationToken).ConfigureAwait(false);
                        (outcome, var chain) = await write(scope).ConfigureAwait(false);
                        return chain;
                    },
                    cancellationToken).ConfigureAwait(false);
            }
            catch (PostgresException failed) when (failed.SqlState == CustodyStatements.ChainBrokenSqlState)
            {
                return CustodyRefusals.ChainBroken();
            }
        }
    }

    private readonly record struct Writer(long PersonId, int DomainId);
}
