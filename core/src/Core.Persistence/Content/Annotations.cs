using Core.Persistence.Content.Arbitrating;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Platform.Text;
using Npgsql;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Content;

/// <summary>
/// Writes the annotations (issue 122): each a row of its own, written once with its event in one serializable transaction, again after a pause while it conflicts with another
/// (see <see cref="RetryPlan.OfTheChain" />). The database holds the label to the version it names; a target not assigned to the author at the moment of the writing, or an annotation to correct that the domain
/// does not hold, is refused, and nothing is written. The spans of the support go with the annotation, in the same transaction, all or none, and so does the divergence the second reading of an item opens.
/// </summary>
public sealed class Annotations
{
    private const NpgsqlDbType IntegerArray = (NpgsqlDbType)((int)NpgsqlDbType.Array + (int)NpgsqlDbType.Integer);
    private readonly NpgsqlDataSource dataSource;
    private readonly DivergenceComparison comparison;
    private readonly RetryPlan plan;

    /// <summary>The annotations over the database, pausing on the clock given between two tries.</summary>
    /// <param name="dataSource">The source of the connections, with the application's credential.</param>
    /// <param name="time">The clock on which a write that conflicted pauses before it runs again.</param>
    /// <param name="comparison">What says where the two readings of an item differ.</param>
    public Annotations(NpgsqlDataSource dataSource, TimeProvider time, DivergenceComparison comparison)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(comparison);
        this.dataSource = dataSource;
        this.comparison = comparison;
        plan = RetryPlan.OfTheChain(time);
    }

    /// <summary>Whether the batch is an accepted material of the domain, annotated as a whole, with at least one item assigned to the person, who annotates it as a whole.</summary>
    /// <param name="person">The person of the session.</param>
    /// <param name="domainId">The domain of the session.</param>
    /// <param name="batchId">The batch of the material asked.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<bool> ReachesConversationAsync(long person, int domainId, long batchId, CancellationToken cancellationToken) =>
        await AskAsync(person, domainId, (ContentQueries.ReadConversationReached, batchId), cancellationToken).ConfigureAwait(false) is true;

    /// <summary>The clearance of the text of the item as it is now, which a span is written with; none when the item holds no text to read.</summary>
    /// <param name="person">The person of the session.</param>
    /// <param name="domainId">The domain of the session.</param>
    /// <param name="itemId">The item asked.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<long?> ClearanceOfAsync(long person, int domainId, long itemId, CancellationToken cancellationToken) =>
        (long?)await AskAsync(person, domainId, (ContentQueries.ReadItemClearance, itemId), cancellationToken).ConfigureAwait(false);

    /// <summary>The clearance of the text of each of the items as it is now, read at once; an item that holds no text to read is not there.</summary>
    /// <param name="person">The person of the session.</param>
    /// <param name="domainId">The domain of the session.</param>
    /// <param name="items">The items asked.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<IReadOnlyDictionary<long, long>> ClearancesOfAsync(long person, int domainId, IEnumerable<long> items, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(items);
        var transaction = await ContentTransaction.BeginAsync(dataSource, ContentActor.Person(person), domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            return (await ClearancesAsync(transaction.AsCustodyScope(), items, cancellationToken).ConfigureAwait(false)).ToDictionary(read => read.Item, read => read.Clearance);
        }
    }

    /// <summary>Writes the annotation with its event, or says why it wrote nothing.</summary>
    /// <param name="row">The annotation, already judged against the version in force.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    public Task<AnnotationResult> RecordAsync(AnnotationRow row, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(row);
        return RetriedAsync(row, reading: null, cancellationToken);
    }

    /// <summary>Writes the reading of an item by its spans with its event, and each span with its own, all or none, or says why it wrote nothing; the identifier answered is the one of the reading.</summary>
    /// <param name="reading">The reading, already judged against the version in force.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    public Task<AnnotationResult> RecordReadingAsync(SpanReading reading, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reading);
        return RetriedAsync(reading.Header, reading, cancellationToken);
    }

    private Task<AnnotationResult> RetriedAsync(AnnotationRow row, SpanReading? reading, CancellationToken cancellationToken) =>
        ConflictRetry.RunAsync(() => OnceAsync(row, reading, cancellationToken), result => result.Refusal?.Outcome == CustodyOutcome.Conflict, plan, cancellationToken);

    private async Task<AnnotationResult> OnceAsync(AnnotationRow row, SpanReading? reading, CancellationToken cancellationToken)
    {
        long id = 0;
        var unwritten = AnnotationOutcome.TextChanged;
        CustodyResult? refused = null;
        try
        {
            var recorded = await CustodyTransaction.AppendAfterAsync(dataSource, async scope =>
            {
                await ContentTransaction.DeclareInScopeAsync(scope, ContentActor.Person(row.AuthorId), row.DomainId, cancellationToken).ConfigureAwait(false);
                if (await ScalarAsync(scope, (ContentQueries.ReadOpenCampaign, []), cancellationToken).ConfigureAwait(false) is long open && open != row.Campaign)
                {
                    unwritten = AnnotationOutcome.OtherCampaign;
                    return null;
                }

                if (!await IsAssignedAsync(scope, row, cancellationToken).ConfigureAwait(false))
                {
                    unwritten = AnnotationOutcome.ItemNotFound;
                    return null;
                }

                if (reading is not null)
                {
                    (var read, refused) = await SpanReadings.WrittenAsync(scope, reading, cancellationToken).ConfigureAwait(false);
                    id = read ?? 0;
                    return read is null || refused is not null ? null : CustodyEvent.ReadingRecorded(row.AuthorId, id);
                }

                if (await WrittenAsync(scope, row, cancellationToken).ConfigureAwait(false) is not { } written)
                {
                    return null;
                }

                id = written;
                refused = await DivergenceOpening.OpenAsync(scope, comparison, row, id, cancellationToken).ConfigureAwait(false);
                return refused is not null ? null : CustodyEvent.AnnotationRecorded(row.AuthorId, id);
            }, cancellationToken).ConfigureAwait(false);
            return recorded switch
            {
                null => refused is null ? new AnnotationResult(unwritten) : new AnnotationResult(AnnotationOutcome.NotRecorded) { Refusal = refused },
                { Outcome: CustodyOutcome.Appended } => new AnnotationResult(AnnotationOutcome.Recorded) { Id = id },
                _ => new AnnotationResult(AnnotationOutcome.NotRecorded) { Refusal = recorded },
            };
        }
        catch (PostgresException failed) when (failed.SqlState == CustodyStatements.ChainBrokenSqlState)
        {
            return new AnnotationResult(AnnotationOutcome.NotRecorded) { Refusal = CustodyRefusals.ChainBroken() };
        }
        catch (PostgresException failed) when (failed.ConstraintName == "divergence_once_per_item")
        {
            return new AnnotationResult(AnnotationOutcome.NotRecorded) { Refusal = CustodyRefusals.Conflict() };
        }
        catch (PostgresException failed) when (RefusalOf(failed) is { } outcome)
        {
            return new AnnotationResult(outcome);
        }
    }

    /// <summary>
    /// Whether the target is assigned to the author, and the item, unless a decision on it is corrected, in their queue; read in the transaction that writes, so that a removal or another recording
    /// committed meanwhile is seen, or makes the writing run again.
    /// </summary>
    private static async Task<bool> IsAssignedAsync(CustodyScope scope, AnnotationRow row, CancellationToken cancellationToken)
    {
        var ofTheItem = row.Corrects is null ? ContentQueries.ReadItemReach : ContentQueries.ReadAssignmentsInForce;
        (string Statement, Bound[] Values) asked = row.BatchId is { } batch
            ? (ContentQueries.ReadConversationReached, [new("id", NpgsqlDbType.Bigint, batch)])
            : (ofTheItem,
                // With no term no draft of the whole stands, and it opens the item to nothing here.
                [new("person", NpgsqlDbType.Bigint, row.AuthorId), new("item", NpgsqlDbType.Bigint, row.ItemId), new("lifetime", NpgsqlDbType.Interval, TimeSpan.Zero)]);
        return await ScalarAsync(scope, asked, cancellationToken).ConfigureAwait(false) is not null;
    }

    /// <summary>The annotation and each span of its support; none when a text changed since it was shown, and then nothing of them is kept.</summary>
    internal static async Task<long?> WrittenAsync(CustodyScope scope, AnnotationRow row, CancellationToken cancellationToken)
    {
        if (await ScalarAsync(scope, (ContentQueries.InsertAnnotation, Values(row)), cancellationToken).ConfigureAwait(false) is not long written)
        {
            return null;
        }

        var spans = AnnotationSupport.Of(row.Support);
        if (spans.Count == 0)
        {
            return written;
        }

        var cleared = await ClearancesAsync(scope, spans.Select(span => span.ItemId), cancellationToken).ConfigureAwait(false);
        if (!spans.All(span => cleared.Contains((span.ItemId, span.Clearance))))
        {
            return null;
        }

        _ = await ScalarAsync(scope, (ContentQueries.InsertAnnotationSupport, Values(row.DomainId, written, spans)), cancellationToken).ConfigureAwait(false);
        return written;
    }

    private static async Task<HashSet<(long Item, long Clearance)>> ClearancesAsync(CustodyScope scope, IEnumerable<long> items, CancellationToken cancellationToken)
    {
        Bound[] values = [new("items", AssignmentWriting.IdentifierArray, items.Distinct().ToArray())];
        return [.. await RowsAsync(scope, ContentQueries.ReadItemClearances, values, row => (row.GetInt64(0), row.GetInt64(1)), cancellationToken).ConfigureAwait(false)];
    }

    private async Task<object?> AskAsync(long person, int domainId, (string Statement, long Id) asked, CancellationToken cancellationToken)
    {
        var transaction = await ContentTransaction.BeginAsync(dataSource, ContentActor.Person(person), domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var command = transaction.CreateCommand(asked.Statement);
            await using (command.ConfigureAwait(false))
            {
                _ = command.Parameters.Add(new NpgsqlParameter("id", NpgsqlDbType.Bigint) { Value = asked.Id });
                return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private static Bound[] Values(AnnotationRow row) =>
    [
        new("domain", NpgsqlDbType.Integer, row.DomainId), new("author", NpgsqlDbType.Bigint, row.AuthorId), new("version", NpgsqlDbType.Text, row.TaxonomyVersion),
        new("item", NpgsqlDbType.Bigint, row.ItemId), new("reason", NpgsqlDbType.Text, row.UndecidedReason), new("categories", NpgsqlDbType.Text, row.Categories),
        new("principal", NpgsqlDbType.Text, row.Principal), new("derived", NpgsqlDbType.Boolean, row.PrincipalDerived), new("axes", NpgsqlDbType.Text, row.AxisValues),
        new("corrects", NpgsqlDbType.Bigint, row.Corrects), new("provenance", NpgsqlDbType.Text, row.Provenance), new("suggestion", NpgsqlDbType.Text, row.SuggestionVersion),
        new("batch", NpgsqlDbType.Bigint, row.BatchId), new("start", NpgsqlDbType.Integer, row.Span?.Start), new("end", NpgsqlDbType.Integer, row.Span?.End),
        new("unit", NpgsqlDbType.Text, row.Span is null ? null : OffsetUnit.CodePoint), new("clearance", NpgsqlDbType.Bigint, row.Span?.Clearance),
        new("first", NpgsqlDbType.Bigint, row.Scope.FirstItem), new("last", NpgsqlDbType.Bigint, row.Scope.LastItem), new("neighbour", NpgsqlDbType.Boolean, row.Scope.NeighbourRead),
        new("read", NpgsqlDbType.Integer, row.Scope.ItemsRead), new("whole", NpgsqlDbType.Boolean, row.Support is null),
        new("campaign", NpgsqlDbType.Bigint, row.Campaign), new("reading", NpgsqlDbType.Bigint, row.Reading),
    ];

    private static Bound[] Values(int domainId, long annotation, IReadOnlyList<AnnotationSupport> spans) =>
    [
        new("domain", NpgsqlDbType.Integer, domainId), new("annotation", NpgsqlDbType.Bigint, annotation), new("unit", NpgsqlDbType.Text, OffsetUnit.CodePoint),
        new("items", AssignmentWriting.IdentifierArray, spans.Select(span => span.ItemId).ToArray()), new("starts", IntegerArray, spans.Select(span => span.Start).ToArray()),
        new("ends", IntegerArray, spans.Select(span => span.End).ToArray()),
    ];

    /// <summary>
    /// The outcome a refusal by the database names: an annotation to correct the domain or the campaign does not hold, or a correction another wrote first. A label outside the version is none of these: the core
    /// judges it before it writes, so the database refusing it is a defect.
    /// </summary>
    private static AnnotationOutcome? RefusalOf(PostgresException failed) => (failed.SqlState, failed.ConstraintName) switch
    {
        (PostgresErrorCodes.ForeignKeyViolation, "annotation_corrects") => AnnotationOutcome.CorrectedNotFound,
        (CustodyStatements.ReversalSqlState, "annotation_correction_of_the_same") => AnnotationOutcome.CorrectedNotFound,
        (CustodyStatements.ReversalSqlState, "annotation_correction_in_its_campaign") => AnnotationOutcome.CorrectedNotFound,
        (PostgresErrorCodes.UniqueViolation, "annotation_corrected_once") => AnnotationOutcome.AlreadyCorrected,
        (PostgresErrorCodes.CheckViolation, "annotation_campaign_required") => AnnotationOutcome.NoOpenCampaign,
        (CustodyStatements.ReversalSqlState, "annotation_of_open_campaign") => AnnotationOutcome.NoOpenCampaign,
        (CustodyStatements.ReversalSqlState, "annotation_within_its_campaign") => AnnotationOutcome.ItemNotFound,
        (CustodyStatements.ReversalSqlState, "annotation_labeled_sequence_needs_span") => AnnotationOutcome.SpanRequired,
        _ => null,
    };
}
