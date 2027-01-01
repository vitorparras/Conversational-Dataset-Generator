using Core.Persistence.Content.Reading;
using Core.Persistence.Content.Reversal;
using Core.Persistence.Content.Sealing;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Domains;
using Core.Platform.Keys;
using Npgsql;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Content.Glossary;

/// <summary>The doubts about a term: who annotates raises one on a word of an item assigned to them, sealed, and who curates the domain reads the ones no entry answered.</summary>
public sealed class GlossaryDoubts
{
    private readonly NpgsqlDataSource dataSource;
    private readonly ProtectedContent protectedContent;
    private readonly RetryPlan plan;

    /// <summary>The doubts over the database, sealed and opened through the protected content.</summary>
    /// <param name="dataSource">The source of the connections, with the application's credential.</param>
    /// <param name="protectedContent">Seals and opens the terms with the key of their row.</param>
    /// <param name="time">The clock on which a write that conflicted pauses before it runs again.</param>
    public GlossaryDoubts(NpgsqlDataSource dataSource, ProtectedContent protectedContent, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentNullException.ThrowIfNull(protectedContent);
        ArgumentNullException.ThrowIfNull(time);
        (this.dataSource, this.protectedContent) = (dataSource, protectedContent);
        plan = RetryPlan.OfTheChain(time);
    }

    /// <summary>Whether the person annotates in the domain now, which is who raises a doubt there.</summary>
    /// <param name="domainId">The domain of the item.</param>
    /// <param name="personId">Who would raise it.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<bool> MayRaiseAsync(int domainId, long personId, CancellationToken cancellationToken)
    {
        var transaction = await ContentTransaction.BeginAsync(dataSource, ContentActor.Person(personId), domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            return await DomainFunction.IsAnnotationAsync(transaction.AsCustodyScope(), personId, domainId, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Raises the doubt while the person annotates in the domain, the item is assigned to them and its text is the one the word was cut from, or says why not.</summary>
    /// <param name="domainId">The domain of the item.</param>
    /// <param name="personId">Who raises it.</param>
    /// <param name="doubt">The word and where it was cut from.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    /// <exception cref="CustodyChainBrokenException">The chain is broken, and no content is written.</exception>
    public Task<GlossaryDoubtOutcome> RaiseAsync(int domainId, long personId, NewGlossaryDoubt doubt, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(doubt);
        ArgumentException.ThrowIfNullOrWhiteSpace(doubt.Term);
        return RaiseSealedAsync(domainId, personId, doubt, cancellationToken);
    }

    /// <summary>
    /// The terms no entry answered, the one asked about last first, each once however many times it was asked, whatever the case of its letters. None when one of them cannot be opened,
    /// since a list with a term missing would say nobody asked about it. No text of an item is opened.
    /// </summary>
    /// <param name="actor">Who reads; only who curates the domain is shown any.</param>
    /// <param name="domainId">The domain of the doubts.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<IReadOnlyList<GlossaryDoubt>?> ReadOpenAsync(ContentActor actor, int domainId, CancellationToken cancellationToken)
    {
        var rows = await StoredAsync(actor, domainId, cancellationToken).ConfigureAwait(false);
        var lost = await DeclaredKeyLoss.ScopesAsync(dataSource, cancellationToken).ConfigureAwait(false);
        try
        {
            return rows.Exists(row => SealedValueRefusal.Of(lost, protectedContent, row.Term, row.Key) is not null)
                ? null
                : [.. rows
                    .Select(row => (row.Record, Term: protectedContent.Open(ContentColumns.DoubtTerm, domainId, row.Term, row.Key)))
                    .GroupBy(row => row.Term, row => row.Record, StringComparer.OrdinalIgnoreCase)
                    .Select(asked => new GlossaryDoubt(asked.Key, [.. asked]))];
        }
        catch (EnvelopeRefusedException)
        {
            return null;
        }
    }

    // Serializable, as the rerun that changes a text is: the one of the two that commits last, the doubt on the old text or the change that did not see the doubt, is refused and runs again.
    // The confirmation of a report is read committed and holds the item instead: the doubt waits for it, and is refused and runs again.
    private async Task<GlossaryDoubtOutcome> RaiseSealedAsync(int domainId, long personId, NewGlossaryDoubt doubt, CancellationToken cancellationToken)
    {
        var values = Sealed(domainId, personId, doubt);
        var outcome = GlossaryDoubtOutcome.NotRaised;
        var recorded = await ConflictRetry.RunAsync(OnceAsync, result => result?.Outcome == CustodyOutcome.Conflict, plan, cancellationToken).ConfigureAwait(false);
        return recorded is null or { Outcome: CustodyOutcome.Appended } ? outcome : GlossaryDoubtOutcome.NotRaised;

        async Task<CustodyResult?> OnceAsync()
        {
            try
            {
                return await CustodyTransaction.AppendAfterAsync(
                    dataSource,
                    async scope =>
                    {
                        await ContentTransaction.DeclareInScopeAsync(scope, ContentActor.Person(personId), domainId, cancellationToken).ConfigureAwait(false);
                        // The transaction reads one snapshot, so the function that passes here is the one the row policy and the trigger of the table see at the insertion.
                        (outcome, var raised) = await DomainFunction.IsAnnotationAsync(scope, personId, domainId, cancellationToken).ConfigureAwait(false)
                            ? await RaisedInAsync(scope, doubt, values, cancellationToken).ConfigureAwait(false)
                            : (GlossaryDoubtOutcome.NotAnnotation, null);
                        return raised is { } id ? CustodyEvent.GlossaryDoubtRaised(personId, id) : null;
                    },
                    cancellationToken).ConfigureAwait(false);
            }
            catch (PostgresException refused) when (refused.SqlState == CustodyStatements.ChainBrokenSqlState)
            {
                throw new CustodyChainBrokenException();
            }
        }
    }

    private static async Task<(GlossaryDoubtOutcome Outcome, long? Id)> RaisedInAsync(CustodyScope scope, NewGlossaryDoubt doubt, Bound[] values, CancellationToken cancellationToken)
    {
        if (await ScalarAsync(scope, (ContentQueries.ReadAssignmentsInForce, values), cancellationToken).ConfigureAwait(false) is null)
        {
            return (GlossaryDoubtOutcome.ItemNotFound, null);
        }

        if (await ScalarAsync(scope, (ContentQueries.ReadItemClearance, values), cancellationToken).ConfigureAwait(false) is not long current || current != doubt.Clearance)
        {
            return (GlossaryDoubtOutcome.TextChanged, null);
        }

        return (GlossaryDoubtOutcome.Raised, (long)(await ScalarAsync(scope, (ContentQueries.InsertGlossaryDoubt, values), cancellationToken).ConfigureAwait(false))!);
    }

    private Bound[] Sealed(int domainId, long personId, NewGlossaryDoubt doubt)
    {
        using var sealing = protectedContent.Begin(ContentColumns.DoubtKey, domainId);
        return
        [
            new("domain", NpgsqlDbType.Integer, domainId), new("person", NpgsqlDbType.Bigint, personId),
            new("item", NpgsqlDbType.Bigint, doubt.ItemId), new("id", NpgsqlDbType.Bigint, doubt.ItemId),
            new("term", NpgsqlDbType.Bytea, sealing.Seal(ContentColumns.DoubtTerm, doubt.Term).Envelope.ToArray()),
            new("epoch", NpgsqlDbType.Integer, sealing.Stored.Epoch), new("wrapped", NpgsqlDbType.Bytea, sealing.Stored.Wrapped.ToArray()),
        ];
    }

    private async Task<List<StoredDoubt>> StoredAsync(ContentActor actor, int domainId, CancellationToken cancellationToken)
    {
        var transaction = await ContentTransaction.BeginAsync(dataSource, actor, domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            return await RowsAsync(transaction.AsCustodyScope(), ContentQueries.ReadOpenGlossaryDoubts, [], Stored, cancellationToken).ConfigureAwait(false);
        }
    }

    private static StoredDoubt Stored(NpgsqlDataReader row) =>
        new(
            new GlossaryDoubtRecord(row.GetInt64(0), row.GetInt64(1), row.GetFieldValue<DateTimeOffset>(2)),
            row.GetFieldValue<byte[]>(3),
            new ContentKey(row.GetInt32(4), row.GetFieldValue<byte[]>(5)));

    private sealed record StoredDoubt(GlossaryDoubtRecord Record, byte[] Term, ContentKey Key);
}
