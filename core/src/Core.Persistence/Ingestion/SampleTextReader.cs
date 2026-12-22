using System.Runtime.CompilerServices;
using Core.Persistence.Content;
using Core.Persistence.Content.Reading;
using Core.Persistence.Content.Sealing;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Custody.Chain.Append;
using Core.Persistence.Domains;
using Npgsql;

namespace Core.Persistence.Ingestion;

/// <summary>
/// The reading of the pseudonymized text of an item of the sample while the batch is open (#822, #939): the event goes first, in the same transaction, and when anything refuses nothing is
/// recorded. An item without the pseudonymized text is <see cref="ContentReadOutcome.Empty"/>, and one not cleared for its version <see cref="ContentReadOutcome.Withheld"/>, with nothing
/// recorded and nothing opened; a reader without a grant valid in the domain reads nothing either, and the event names the grant read under.
/// </summary>
public sealed class SampleTextReader
{
    private readonly NpgsqlDataSource dataSource;
    private readonly ProtectedContent protectedContent;

    /// <summary>Reads over the database of the application, opening the text with the keys the host holds.</summary>
    public SampleTextReader(NpgsqlDataSource dataSource, ProtectedContent protectedContent)
    {
        this.dataSource = dataSource;
        this.protectedContent = protectedContent;
    }

    /// <summary>Reads the text of the item of the sample, recording who read it before the text is opened.</summary>
    /// <param name="request">The batch, the item of its sample and the person who reads.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public Task<ContentReadResult> ReadAsync(SampleReading request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.DomainId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.BatchId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.ItemId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.ReaderId);
        return ConflictRetry.RunAsync(() => ReadingAsync(request, cancellationToken), result => result.Refusal?.Outcome == CustodyOutcome.Conflict, RetryPlan.OfTheChain(), cancellationToken);
    }

    private async Task<CustodyResult?> ReadInAsync(CustodyScope scope, SampleReading request, StrongBox<ContentReadResult> answer, CancellationToken cancellationToken)
    {
        await ReviewStatements.DeclareDomainAsync(scope, request.ReaderId, request.DomainId, cancellationToken).ConfigureAwait(false);
        if (await DomainGrantRegistry.InForceAsync(scope.CreateCommand, request.ReaderId, request.DomainId, cancellationToken).ConfigureAwait(false) is not { } grant)
        {
            answer.Value = new ContentReadResult { Outcome = ContentReadOutcome.WithoutGrant, RowId = request.ItemId };
            return null;
        }

        var step = await SampleTextStatements.StepAsync(scope, request, cancellationToken).ConfigureAwait(false);
        if (step is null)
        {
            answer.Value = new ContentReadResult { Outcome = ContentReadOutcome.NotFound, RowId = request.ItemId };
            return null;
        }

        if (step is SampleTextStatements.Absent or SampleTextStatements.Withheld)
        {
            answer.Value = new ContentReadResult { Outcome = step == SampleTextStatements.Withheld ? ContentReadOutcome.Withheld : ContentReadOutcome.Empty, RowId = request.ItemId };
            return null;
        }

        var item = new CustodyItem(CustodyItemKind.ItemText, request.ItemId);
        var appended = await CustodyAppend.AppendAsync(
            scope, CustodyEvent.Of(CustodyAuthor.Person(request.ReaderId), item, CustodyStep.PseudonymizedTextRead, CustodyReason.ContentRead).UnderGrant(grant), cancellationToken).ConfigureAwait(false);
        if (appended.Outcome != CustodyOutcome.Appended)
        {
            answer.Value = new ContentReadResult { Outcome = ContentReadOutcome.NotRecorded, Refusal = appended, RowId = request.ItemId };
            return appended;
        }

        return await OpenedAsync(scope, request, appended, answer, cancellationToken).ConfigureAwait(false);
    }

    private async Task<CustodyResult?> OpenedAsync(
        CustodyScope scope, SampleReading request, CustodyResult appended, StrongBox<ContentReadResult> answer, CancellationToken cancellationToken)
    {
        var stored = await SampleTextStatements.SealedAsync(scope, request, cancellationToken).ConfigureAwait(false);
        if (stored is not { } held)
        {
            answer.Value = new ContentReadResult { Outcome = ContentReadOutcome.NotFound, RowId = request.ItemId };
            return null;
        }

        if (await SealedValueRefusal.OfAsync(dataSource, protectedContent, held.Sealed, held.Key, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            answer.Value = refused with { RowId = request.ItemId };
            return null;
        }

        var text = protectedContent.Open(ContentColumns.PseudonymizedText, request.DomainId, held.Sealed, held.Key);
        answer.Value = new ContentReadResult { Outcome = ContentReadOutcome.Read, Text = text, RowId = request.ItemId };
        return await CustodyAppend.CommitIfAppendedAsync(scope, appended, cancellationToken).ConfigureAwait(false);
    }

    private async Task<ContentReadResult> ReadingAsync(SampleReading request, CancellationToken cancellationToken)
    {
        var answer = new StrongBox<ContentReadResult>(new ContentReadResult { Outcome = ContentReadOutcome.NotFound });
        var recorded = await CustodyTransaction.RunAsync(dataSource, scope => ReadInAsync(scope, request, answer, cancellationToken), cancellationToken).ConfigureAwait(false);
        return recorded?.Outcome == CustodyOutcome.Conflict ? new ContentReadResult { Outcome = ContentReadOutcome.NotRecorded, Refusal = recorded, RowId = request.ItemId } : answer.Value!;
    }
}
