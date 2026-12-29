using Core.Persistence.Content.Reversal;
using Core.Persistence.Content.Writing;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Custody.Chain.Append;
using Core.Persistence.Domains;
using Npgsql;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Content.Reporting;

/// <summary>
/// The open reports of one item, decided together by who curates the domain: the spans confirmed give their place to a marker in the pseudonymized text, and every report is closed with
/// its event, all in one transaction, again after a pause while it conflicts with another (see <see cref="RetryPlan.OfTheChain" />).
/// </summary>
public sealed class ItemReports
{
    private readonly NpgsqlDataSource dataSource;
    private readonly RetryPlan plan;

    /// <summary>The reports over the database, pausing on the clock given between two tries.</summary>
    /// <param name="dataSource">The source of the connections, with the application's credential.</param>
    /// <param name="time">The clock on which a write that conflicted pauses before it runs again.</param>
    public ItemReports(NpgsqlDataSource dataSource, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentNullException.ThrowIfNull(time);
        this.dataSource = dataSource;
        plan = RetryPlan.OfTheChain(time);
    }

    /// <summary>The open reports made on the text the item holds now, in the order of their spans, and how many annotations a change of it leaves stale.</summary>
    /// <param name="reader">Who reads.</param>
    /// <param name="domainId">The domain of the item.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<OpenItemReports> ReadAsync(ContentActor reader, int domainId, long itemId, CancellationToken cancellationToken)
    {
        var transaction = await ContentTransaction.BeginAsync(dataSource, reader, domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var scope = transaction.AsCustodyScope();
            var open = await OpenAsync(scope, itemId, cancellationToken).ConfigureAwait(false);
            var annotations = await ScalarAsync(scope, (ContentQueries.ReadAnnotationsOnSpans, [ItemOf(itemId)]), cancellationToken).ConfigureAwait(false);
            return new OpenItemReports(open, annotations is long count ? count : 0);
        }
    }

    /// <summary>Closes every open report of the item by the decision on its span and replaces the spans confirmed, or writes nothing.</summary>
    /// <param name="replacement">Replaces the spans confirmed in the text of the item.</param>
    /// <param name="decision">The decisions, one for each span the person saw.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    public async Task<ItemDecisionOutcome> DecideAsync(PseudonymizedReplacement replacement, ItemDecision decision, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(replacement);
        ArgumentNullException.ThrowIfNull(decision);
        var (outcome, _) = await ConflictRetry.RunAsync(
            () => OnceAsync(replacement, decision, cancellationToken), answer => answer.Refused?.Outcome == CustodyOutcome.Conflict, plan, cancellationToken).ConfigureAwait(false);
        return outcome;
    }

    private static Bound ItemOf(long itemId) => new("item", NpgsqlDbType.Bigint, itemId);

    private static async Task<List<PersonalDataReport>> OpenAsync(CustodyScope scope, long itemId, CancellationToken cancellationToken)
    {
        var rows = await RowsAsync(scope, ContentQueries.ReadOpenReportsOfItem, [ItemOf(itemId)], PersonalDataReports.RowOf, cancellationToken).ConfigureAwait(false);
        return rows.FindAll(report => report.SameText);
    }

    /// <summary>Whether the decisions are on the reports open now, span by span: one that came since, or was decided, is not among the ones the person saw.</summary>
    private static bool AreTheOnesDecided(IEnumerable<PersonalDataReport> open, ItemDecision decision) =>
        open.GroupBy(report => (report.Start, report.End), report => report.Id).Select(reports => string.Join(',', reports.Order())).Order(StringComparer.Ordinal)
            .SequenceEqual(decision.Spans.Select(span => string.Join(',', span.Reports.Order())).Order(StringComparer.Ordinal), StringComparer.Ordinal);

    /// <summary>Closes the reports of the span, each with its event; what the chain refused, or the report no longer open.</summary>
    private static async Task<(ItemDecisionOutcome Outcome, CustodyResult? Refused)> CloseAsync(
        CustodyScope scope, ItemDecision decision, SpanDecision span, CancellationToken cancellationToken)
    {
        var state = span.DrawMarker is null ? ReportState.Rejected : ReportState.Confirmed;
        foreach (var report in span.Reports)
        {
            Bound[] values =
            [
                new("id", NpgsqlDbType.Bigint, report), new("person", NpgsqlDbType.Bigint, decision.PersonId), new("state", NpgsqlDbType.Text, ReportNames.Of(state)),
            ];
            if (await ScalarAsync(scope, (ContentQueries.ClosePersonalDataReport, values), cancellationToken).ConfigureAwait(false) is null)
            {
                return (await ChangedAsync(scope, decision, cancellationToken).ConfigureAwait(false), null);
            }

            var closed = state == ReportState.Confirmed
                ? CustodyEvent.ReportConfirmed(decision.PersonId, report, decision.ItemId)
                : CustodyEvent.ReportRejected(decision.PersonId, report, decision.ItemId);
            var chain = await CustodyAppend.AppendAsync(scope, closed, cancellationToken).ConfigureAwait(false);
            if (chain.Outcome != CustodyOutcome.Appended)
            {
                return (ItemDecisionOutcome.NotRecorded, chain);
            }
        }

        return (ItemDecisionOutcome.Decided, null);
    }

    /// <summary>Why a report seen is out of reach: with the curation lost meanwhile the row policy hides it, as a decision of another closes it.</summary>
    private static async Task<ItemDecisionOutcome> ChangedAsync(CustodyScope scope, ItemDecision decision, CancellationToken cancellationToken) =>
        await DomainFunction.IsCurationAsync(scope, decision.PersonId, decision.DomainId, cancellationToken).ConfigureAwait(false)
            ? ItemDecisionOutcome.Changed
            : ItemDecisionOutcome.NotCuration;

    /// <summary>
    /// One try, in read committed: each statement sees what others committed before it, so the loss of the curation meanwhile is met by the database, and the item is held before its
    /// reports are read, so that no other report of it comes between.
    /// </summary>
    private async Task<(ItemDecisionOutcome Outcome, CustodyResult? Refused)> OnceAsync(
        PseudonymizedReplacement replacement, ItemDecision decision, CancellationToken cancellationToken)
    {
        var transaction = await ContentTransaction.BeginAsync(dataSource, ContentActor.Person(decision.PersonId), decision.DomainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            try
            {
                var answer = await DecideInAsync(transaction.AsCustodyScope(), replacement, decision, cancellationToken).ConfigureAwait(false);
                if (answer.Outcome == ItemDecisionOutcome.Decided)
                {
                    await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
                }

                return answer;
            }
            catch (PostgresException failed) when (failed.SqlState == PostgresErrorCodes.DeadlockDetected)
            {
                return (ItemDecisionOutcome.NotRecorded, CustodyRefusals.Conflict());
            }
            catch (PostgresException failed) when (failed.SqlState == CustodyStatements.ChainBrokenSqlState)
            {
                return (ItemDecisionOutcome.NotRecorded, CustodyRefusals.ChainBroken());
            }
            catch (PostgresException failed) when (failed.ConstraintName == "personal_data_report_decided_by_the_curation")
            {
                return (ItemDecisionOutcome.NotCuration, null);
            }
            catch (PostgresException failed) when (failed.SqlState is PostgresErrorCodes.InsufficientPrivilege or CustodyStatements.EmptiedSqlState or CustodyStatements.WithoutEventSqlState)
            {
                // With the curation lost after the report was closed, the row policy refuses, or hides the report from the triggers of the text: only the function, read again, tells why.
                if (await StillCuratesAsync(decision, cancellationToken).ConfigureAwait(false))
                {
                    throw;
                }

                return (ItemDecisionOutcome.NotCuration, null);
            }
        }
    }

    private static async Task<(ItemDecisionOutcome Outcome, CustodyResult? Refused)> DecideInAsync(
        CustodyScope scope, PseudonymizedReplacement replacement, ItemDecision decision, CancellationToken cancellationToken)
    {
        var held = await PseudonymizedReplacement.HoldAsync(scope, (decision.DomainId, decision.ItemId), cancellationToken).ConfigureAwait(false);
        var open = await OpenAsync(scope, decision.ItemId, cancellationToken).ConfigureAwait(false);
        if (held is null || open.Count == 0 || !AreTheOnesDecided(open, decision))
        {
            return (await ChangedAsync(scope, decision, cancellationToken).ConfigureAwait(false), null);
        }

        if (open.Any(report => report.ReportedBy == decision.PersonId))
        {
            var curates = await DomainFunction.IsCurationAsync(scope, decision.PersonId, decision.DomainId, cancellationToken).ConfigureAwait(false);
            return (curates ? ItemDecisionOutcome.OwnReport : ItemDecisionOutcome.NotCuration, null);
        }

        foreach (var span in decision.Spans)
        {
            var closed = await CloseAsync(scope, decision, span, cancellationToken).ConfigureAwait(false);
            if (closed.Outcome != ItemDecisionOutcome.Decided)
            {
                return closed;
            }
        }

        var confirmed = ConfirmedOf(open, decision);
        if (confirmed.Count == 0)
        {
            return (ItemDecisionOutcome.Decided, null);
        }

        var replaced = await replacement.ReplaceAsync(scope, held, confirmed, cancellationToken).ConfigureAwait(false);
        if (replaced is null)
        {
            return (ItemDecisionOutcome.TextUnavailable, null);
        }

        return replaced.Outcome == CustodyOutcome.Appended ? (ItemDecisionOutcome.Decided, null) : (ItemDecisionOutcome.NotRecorded, replaced);
    }

    private static List<SpanReplacement> ConfirmedOf(List<PersonalDataReport> open, ItemDecision decision)
    {
        var places = open.ToDictionary(report => report.Id);
        var confirmed = new List<SpanReplacement>();
        foreach (var span in decision.Spans)
        {
            if (span.DrawMarker is { } draw)
            {
                var place = places[span.Reports[0]];
                confirmed.Add(new SpanReplacement(place.Start, place.End, draw));
            }
        }

        return confirmed;
    }

    private async Task<bool> StillCuratesAsync(ItemDecision decision, CancellationToken cancellationToken)
    {
        var transaction = await ContentTransaction.BeginAsync(dataSource, ContentActor.Person(decision.PersonId), decision.DomainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            return await DomainFunction.IsCurationAsync(transaction.AsCustodyScope(), decision.PersonId, decision.DomainId, cancellationToken).ConfigureAwait(false);
        }
    }
}
