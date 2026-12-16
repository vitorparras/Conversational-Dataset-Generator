using Core.Persistence.Content.Reading;
using Core.Persistence.Content.Sealing;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Custody.Chain.Append;
using Npgsql;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;
using Answer = System.Func<Core.Persistence.Content.Rerun.RerunSource, Core.Persistence.Content.Rerun.RerunAnswer>;
using Preparing = System.Func<
    Core.Persistence.Content.Rerun.RerunSource,
    System.Threading.CancellationToken,
    System.Threading.Tasks.Task<System.Func<Core.Persistence.Content.Rerun.RerunSource, Core.Persistence.Content.Rerun.RerunAnswer>>>;

namespace Core.Persistence.Content.Rerun;

/// <summary>
/// The rerun of one held item over its raw text (issue 97), in one serializable transaction: the item is read, the domain reruns it, and the event item_resanitized, the conclusion in the
/// queue and the new sanitization are written together or not at all, with the new pseudonymized text and map of an item pseudonymized. An identical text is not written again; an emptied
/// item, one whose key was declared lost, one with a report confirmed or one never decided is refused with the reason; a transaction the database stopped for another gives the item back without spending a try, and a
/// label the installation did not load spends one. What may ask the service is prepared before the transaction, from the item read then, and the transaction only writes: an item
/// that changed in between is given back without spending a try, and nothing of it is written.
/// </summary>
public sealed class ItemResanitizer
{
    private const NpgsqlDbType IntegerArray = (NpgsqlDbType)((int)NpgsqlDbType.Array + (int)NpgsqlDbType.Integer);

    private readonly NpgsqlDataSource dataSource;
    private readonly ProtectedContent protectedContent;
    private readonly ProtectedContentReader reader;
    private readonly TimeProvider time;

    /// <summary>The rerun over the database, opening and sealing the texts by the protected content, at the moments the clock gives.</summary>
    /// <param name="dataSource">The source of the connections, with the application's credential.</param>
    /// <param name="protectedContent">Opens the raw text and seals the new one with the key of the item.</param>
    /// <param name="reader">Opens what the item and its batch hold before the transaction, each with the event of the system's reading recorded first.</param>
    /// <param name="time">The clock of the holds and the conclusions.</param>
    public ItemResanitizer(NpgsqlDataSource dataSource, ProtectedContent protectedContent, ProtectedContentReader reader, TimeProvider time)
    {
        this.dataSource = dataSource;
        this.protectedContent = protectedContent;
        this.reader = reader;
        this.time = time;
    }

    /// <summary>Reruns the held item by the rerun of the domain, given what the item holds; none from it refuses the item as undecided, and an exception leaves it as it was, held.</summary>
    public Task<RerunResult> ResanitizeAsync(RerunHold hold, Func<RerunSource, Resanitized?> rerun, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rerun);
        return ResanitizingAsync(hold, (_, _) => Task.FromResult<Answer>(held => RerunAnswer.Of(rerun(held))), cancellationToken);
    }

    /// <summary>
    /// Reruns the held item by the answer the domain prepares, before the transaction, from what the item held then, and which may ask the service: a refusal concludes it with its reason,
    /// and no answer spends a try of it.
    /// </summary>
    public Task<RerunResult> ResanitizeAsync(RerunHold hold, Preparing rerun, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rerun);
        return ResanitizingAsync(hold, rerun, cancellationToken);
    }

    private async Task<RerunResult> ResanitizingAsync(RerunHold hold, Preparing rerun, CancellationToken cancellationToken)
    {
        var (before, unrecorded) = await RerunItemSource.BeforeAsync(dataSource, reader, hold, time, cancellationToken).ConfigureAwait(false);
        if (unrecorded)
        {
            return new RerunResult(RerunOutcome.NotRecorded);
        }

        (RerunSource Source, Answer Answer)? asked = before is null ? null : (before, await rerun(before, cancellationToken).ConfigureAwait(false));
        var now = time.GetUtcNow();
        var judged = new RerunResult(RerunOutcome.NotHeld);
        var recorded = await CustodyTransaction.RunAsync(dataSource, async scope =>
        {
            (judged, var appended) = await TreatInAsync(scope, hold, asked, now, cancellationToken).ConfigureAwait(false);
            return appended;
        }, cancellationToken).ConfigureAwait(false);
        if (recorded?.Outcome == CustodyOutcome.Conflict || judged.Outcome == RerunOutcome.Returned)
        {
            return new RerunResult(await SpendAsync(dataSource, hold, ContentQueries.CloseRerunReturned, RerunOutcome.Returned, now, cancellationToken).ConfigureAwait(false));
        }

        if (judged.Outcome == RerunOutcome.Failed)
        {
            var failed = await SpendAsync(dataSource, hold, ContentQueries.CloseRerunFailed, RerunOutcome.Failed, time.GetUtcNow(), cancellationToken).ConfigureAwait(false);
            return new RerunResult(failed, Refusal: failed == RerunOutcome.Refused ? RerunRefusal.Failed : null);
        }

        return recorded is null or { Outcome: CustodyOutcome.Appended } ? judged : new RerunResult(RerunOutcome.NotRecorded);
    }

    private async Task<(RerunResult, CustodyResult?)> TreatInAsync(
        CustodyScope scope, RerunHold hold, (RerunSource Source, Answer Answer)? askedBefore, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await ContentTransaction.DeclareInScopeAsync(scope, ContentActor.Of(SystemWork.SanitizationRerun), hold.DomainId, cancellationToken).ConfigureAwait(false);
        var found = await RerunItemSource.ReadAsync(scope, hold.ItemId, cancellationToken).ConfigureAwait(false);
        if (found is not [{ } stored])
        {
            return await FinishAsync(scope, hold, now, new RerunResult(RerunOutcome.Refused, Refusal: RerunRefusal.Emptied), null, cancellationToken).ConfigureAwait(false);
        }

        if (await ScalarAsync(scope, (ContentQueries.ReadConfirmedReportOfItem, [new("item", NpgsqlDbType.Bigint, hold.ItemId)]), cancellationToken).ConfigureAwait(false) is true)
        {
            return await FinishAsync(scope, hold, now, new RerunResult(RerunOutcome.Refused, Refusal: RerunRefusal.ReportConfirmed), null, cancellationToken).ConfigureAwait(false);
        }

        if (await RerunItemSource.RefusalAsync((dataSource, protectedContent), stored, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return refused.Outcome == ContentReadOutcome.KeyLossDeclared
                ? await FinishAsync(scope, hold, now, new RerunResult(RerunOutcome.Refused, Refusal: RerunRefusal.KeyLost), null, cancellationToken).ConfigureAwait(false)
                : (new RerunResult(RerunOutcome.Failed), null);
        }

        return askedBefore is { } asked && asked.Source.Holds(stored, await RerunItemSource.LayoutAsync(scope, hold.ItemId, cancellationToken).ConfigureAwait(false))
            ? await AnsweredAsync(scope, hold, now, stored, asked.Source, asked.Answer, cancellationToken).ConfigureAwait(false)
            : (new RerunResult(RerunOutcome.Returned), null);
    }

    /// <summary>The item, read again as it was when its answer was prepared, given the answer: refused with the reason, failed when the service did not answer, or written.</summary>
    private async Task<(RerunResult, CustodyResult?)> AnsweredAsync(
        CustodyScope scope,
        RerunHold hold,
        DateTimeOffset now,
        RerunItemSource.StoredItem stored,
        RerunSource source,
        Answer preparedAnswer,
        CancellationToken cancellationToken)
    {
        var answer = await RerunMarkers.DrawnAsync(scope, hold, preparedAnswer, source, cancellationToken).ConfigureAwait(false);
        if (answer.Produced is not { } produced)
        {
            return answer.Refusal is { } refusal
                ? await FinishAsync(scope, hold, now, new RerunResult(RerunOutcome.Refused, Refusal: refusal), null, cancellationToken).ConfigureAwait(false)
                : (new RerunResult(RerunOutcome.Failed), null);
        }

        Task<CustodyResult?> Write() => WriteAsync(scope, StatementOf(produced, stored.Version), hold, produced, stored, cancellationToken);
        return await FinishAsync(scope, hold, now, new RerunResult(produced.Identical ? RerunOutcome.Identical : RerunOutcome.Replaced), (produced, Write), cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// The event and the conclusion in the queue first, as the database asks, with the versions of the recognizer of a new analysis, then the change of the item, and the commit;
    /// nothing is kept when the hold is no longer this one, nor when the event of the clearance of the item changed is refused.
    /// </summary>
    private static async Task<(RerunResult, CustodyResult?)> FinishAsync(
        CustodyScope scope,
        RerunHold hold,
        DateTimeOffset now,
        RerunResult result,
        (Resanitized Produced, Func<Task<CustodyResult?>> Write)? written,
        CancellationToken cancellationToken)
    {
        var (name, reason) = Concluded(result.Outcome);
        var appended = await CustodyAppend.AppendAsync(scope, CustodyEvent.ItemResanitized(hold.ItemId, reason, hold.Version), cancellationToken).ConfigureAwait(false);
        Bound[] closing = [.. Of(hold, now), new("result", NpgsqlDbType.Text, name), new("refusal", NpgsqlDbType.Text, result.Refusal is { } refusal ? NameOf(refusal) : null),
            new("model", NpgsqlDbType.Text, written?.Produced.ModelVersion), new("contract", NpgsqlDbType.Text, written?.Produced.ContractVersion)];
        if (appended.Outcome != CustodyOutcome.Appended || await ScalarAsync(scope, (ContentQueries.CloseRerunItem, closing), cancellationToken).ConfigureAwait(false) is null)
        {
            return (new RerunResult(RerunOutcome.NotHeld), appended.Outcome == CustodyOutcome.Appended ? null : appended);
        }

        if (written is { } change && await change.Write().ConfigureAwait(false) is { Outcome: not CustodyOutcome.Appended } refused)
        {
            return (new RerunResult(RerunOutcome.NotHeld), refused);
        }

        return (result, await CustodyAppend.CommitIfAppendedAsync(scope, appended, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>The name the queue keeps for the result, and the reason of its event.</summary>
    private static (string Name, CustodyReason Reason) Concluded(RerunOutcome outcome)
    {
        if (outcome == RerunOutcome.Identical)
        {
            return ("identical", CustodyReason.SanitizationIdentical);
        }

        return outcome == RerunOutcome.Replaced ? ("replaced", CustodyReason.SanitizationReplaced) : ("refused", CustodyReason.SanitizationRefused);
    }

    /// <summary>
    /// The change of the item: none for the same text of the same version, the counts and the version for the same text of another, with the first pseudonymized text of an item that
    /// held none, and everything for a new text; an item changed is cleared again, after the change, for the version written.
    /// </summary>
    private static string? StatementOf(Resanitized produced, string? storedVersion)
    {
        if (!produced.Identical)
        {
            return ContentQueries.CloseItemResanitization;
        }

        if (produced.Pseudonymized is not null)
        {
            return ContentQueries.CloseItemFirstRecount;
        }

        return string.Equals(produced.Version, storedVersion, StringComparison.Ordinal) ? null : ContentQueries.CloseItemRecount;
    }

    /// <summary>The change of the item and, when the item was changed, its clearance with the event of it; the event refused is answered, for nothing to be kept.</summary>
    private async Task<CustodyResult?> WriteAsync(
        CustodyScope scope, string? statement, RerunHold hold, Resanitized produced, RerunItemSource.StoredItem stored, CancellationToken cancellationToken)
    {
        if (produced.Map is { } map)
        {
            await RerunMarkers.RemapAsync(scope, protectedContent, hold, map, stored.MapKey, cancellationToken).ConfigureAwait(false);
        }

        if (statement is null)
        {
            return null;
        }

        byte[] Sealed(ProtectedColumn column, string text) => protectedContent.Reseal(column, hold.DomainId, stored.Key, text).Envelope.ToArray();
        var replaced = statement == ContentQueries.CloseItemResanitization;
        Bound[] values =
        [
            new("domain", NpgsqlDbType.Integer, hold.DomainId), new("id", NpgsqlDbType.Bigint, hold.ItemId), new("version", NpgsqlDbType.Text, produced.Version),
            new("steps", NpgsqlDbType.Text, produced.Steps), new("trail", NpgsqlDbType.Bytea, Sealed(ContentColumns.SanitizationTrail, produced.Trail)),
            new("counts", IntegerArray, produced.Counts.ToArray()), new("untreated", IntegerArray, produced.Untreated.ToArray()),
            new("sanitized", NpgsqlDbType.Bytea, replaced ? Sealed(ContentColumns.SanitizedText, produced.Text) : null),
            new("pseudonymized", NpgsqlDbType.Bytea, produced.Pseudonymized is { } swapped ? Sealed(ContentColumns.PseudonymizedText, swapped) : null),
        ];
        if (await ScalarAsync(scope, (statement, values), cancellationToken).ConfigureAwait(false) is null)
        {
            return null;
        }

        Bound[] cleared = [new("domain", NpgsqlDbType.Integer, hold.DomainId), new("item", NpgsqlDbType.Bigint, hold.ItemId), new("version", NpgsqlDbType.Text, produced.Version)];
        _ = await ScalarAsync(scope, (ContentQueries.InsertItemClearance, cleared), cancellationToken).ConfigureAwait(false);
        return await CustodyAppend.AppendAsync(scope, CustodyEvent.ItemCleared(hold.ItemId), cancellationToken).ConfigureAwait(false);
    }
}
