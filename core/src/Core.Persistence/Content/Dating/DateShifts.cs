using Core.Ingestion.Contracts.Dating;
using Core.Persistence.Content.Reading;
using Core.Persistence.Content.Sealing;
using Core.Persistence.Content.Writing;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain.Append;
using Core.Platform.Keys;
using Npgsql;

namespace Core.Persistence.Content.Dating;

/// <summary>
/// The shift of the dates of each domain, kept in a row of its own, sealed with the purpose of the shift and the key of the row (decision 0020). What the row comes to is the
/// rule's (<see cref="DateShiftRule"/>): this only reads the row of the domain, opens it, and keeps the shift the rule drew.
/// </summary>
public sealed class DateShifts
{
    // Another writer of the chain is a passing conflict, and the whole draw is tried again after it.
    private static readonly RetryPlan Conflicts = RetryPlan.OfTheChain();

    private readonly NpgsqlDataSource dataSource;
    private readonly ProtectedContent protectedContent;

    /// <summary>The shifts of the domains, read and kept through the data source and sealed through the protected content.</summary>
    /// <param name="dataSource">The data source of the application credential.</param>
    /// <param name="protectedContent">Seals and opens the shift with the key of its row.</param>
    public DateShifts(NpgsqlDataSource dataSource, ProtectedContent protectedContent)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentNullException.ThrowIfNull(protectedContent);
        this.dataSource = dataSource;
        this.protectedContent = protectedContent;
    }

    /// <summary>
    /// The shift of the domain, drawn and kept the first time and read every time after; when two draw at once the second loses to the first and reads it. A row that does not open, or that is missing after an export was produced,
    /// answers the loss, and nothing is drawn over it. The draw that is kept leaves an event in the chain, in the same transaction.
    /// </summary>
    /// <param name="actor">Who the shift is established for.</param>
    /// <param name="domainId">The domain whose shift it is.</param>
    /// <param name="cancellationToken">Cancels the reading and the keeping.</param>
    /// <exception cref="InvalidOperationException">The chain did not take the event; nothing was kept.</exception>
    public async Task<DateShiftReading> EstablishAsync(ContentActor actor, int domainId, CancellationToken cancellationToken)
    {
        var (reading, refused) = await ConflictRetry.RunAsync(OnceAsync, tried => tried.Refused is { } conflict && WriteRefusals.Conflicts(conflict), Conflicts, cancellationToken)
            .ConfigureAwait(false);
        return reading ?? throw WriteRefusals.Of(refused!) ?? new InvalidOperationException("The shift of the dates could not be kept.", refused);

        async Task<(DateShiftReading? Reading, PostgresException? Refused)> OnceAsync()
        {
            try
            {
                return (await EstablishingAsync(actor, domainId, cancellationToken).ConfigureAwait(false), null);
            }
            catch (PostgresException conflict) when (WriteRefusals.Conflicts(conflict) || WriteRefusals.Of(conflict) is not null)
            {
                return (null, conflict);
            }
        }
    }

    /// <summary>The shift the domain holds, or its loss, without ever drawing one; null when it holds none.</summary>
    /// <param name="actor">Who the shift is read for.</param>
    /// <param name="domainId">The domain whose shift it is.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<DateShiftReading?> ReadAsync(ContentActor actor, int domainId, CancellationToken cancellationToken)
    {
        var transaction = await ContentTransaction.BeginAsync(dataSource, actor, domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var stored = await StoredAsync(transaction, domainId, cancellationToken).ConfigureAwait(false);
            return stored.Held ? DateShiftRule.Establish(stored) : null;
        }
    }

    private async Task<DateShiftReading> EstablishingAsync(ContentActor actor, int domainId, CancellationToken cancellationToken)
    {
        var transaction = await ContentTransaction.BeginAsync(dataSource, actor, domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var reading = DateShiftRule.Establish(await StoredAsync(transaction, domainId, cancellationToken).ConfigureAwait(false));
            if (reading.Outcome == DateShiftOutcome.Drawn)
            {
                await KeepAsync(transaction, domainId, reading.Shift!, cancellationToken).ConfigureAwait(false);
                reading = DateShiftRule.Establish(await StoredAsync(transaction, domainId, cancellationToken).ConfigureAwait(false));
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return reading;
        }
    }

    private async Task KeepAsync(ContentTransaction transaction, int domainId, DateShift drawn, CancellationToken cancellationToken)
    {
        using var sealing = protectedContent.Begin(ContentColumns.DateShiftKey, domainId);
        if (await DateShiftStatements.InsertAsync(transaction, domainId, sealing.Seal(ContentColumns.DateShift, drawn.Stored), sealing.Stored, cancellationToken).ConfigureAwait(false))
        {
            _ = await CustodyAppend.AppendOrRefuseAsync(transaction.AsCustodyScope(), CustodyEvent.DateShiftDrawn(domainId), cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>The row of the domain: none, one that is missing though an export was already produced with it, one that does not open (its loss declared, its label or its epoch not loaded, or bytes that do not authenticate), or what it opens to.</summary>
    private async Task<StoredDateShift> StoredAsync(ContentTransaction transaction, int domainId, CancellationToken cancellationToken)
    {
        if (await DateShiftStatements.ReadAsync(transaction, domainId, cancellationToken).ConfigureAwait(false) is not { } row)
        {
            return await DateShiftStatements.ReadWhetherProducedAsync(transaction, domainId, cancellationToken).ConfigureAwait(false) ? StoredDateShift.Unopened : StoredDateShift.None;
        }

        try
        {
            return await SealedValueRefusal.OfAsync(dataSource, protectedContent, row.Envelope, row.Key, cancellationToken).ConfigureAwait(false) is null
                ? StoredDateShift.Opened(protectedContent.Open(ContentColumns.DateShift, domainId, row.Envelope, row.Key))
                : StoredDateShift.Unopened;
        }
        catch (EnvelopeRefusedException)
        {
            return StoredDateShift.Unopened;
        }
    }
}
