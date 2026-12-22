using System.Data;
using Core.Persistence.Content.Sealing;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain.Append;
using Core.Persistence.Domains;
using Core.Persistence.Ingestion;
using Npgsql;
using NpgsqlTypes;

namespace Core.Persistence.Content.Reading;

/// <summary>
/// The opening of a block of the items of a material (issue 126), all or nothing in one transaction. Each item is read by a statement of its own and its reading recorded in the chain under the grant of the person, so that the server's log and
/// the chain count it alike; a block the chain refuses for one item opens none and records none, and no text is opened before the transaction commits.
/// </summary>
public sealed class MaterialReader
{
    /// <summary>The lock of the person and the item an opening from a page takes, so that two openings of one pair run in turn and those of any other pair never wait on it.</summary>
    internal const string PairLock = "SELECT pg_advisory_xact_lock(hashtext('item_reading:' || @person), hashtext(@item::text))";

    private readonly NpgsqlDataSource dataSource;
    private readonly ProtectedContent protectedContent;

    /// <summary>The reader over the database and the sealing of the installation.</summary>
    /// <param name="dataSource">The database the material is read from.</param>
    /// <param name="protectedContent">Opens the texts once their readings are recorded.</param>
    public MaterialReader(NpgsqlDataSource dataSource, ProtectedContent protectedContent)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentNullException.ThrowIfNull(protectedContent);
        this.dataSource = dataSource;
        this.protectedContent = protectedContent;
    }

    /// <summary>Opens the pseudonymized text of each item given, all or nothing, the person reading under the grant in force in the domain.</summary>
    /// <param name="actor">The person who reads; the system reads no block.</param>
    /// <param name="domainId">The domain the person works in, from the session.</param>
    /// <param name="items">The items of the block, in the order they are shown.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public Task<BlockRead> OpenAsync(ContentActor actor, int domainId, IReadOnlyList<long> items, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(items);
        return RetriedAsync(actor, domainId, items, seen: null, cancellationToken);
    }

    /// <summary>
    /// Opens the pseudonymized text of the item from a page that saw the count of readings given (issue 1330): under the lock of the person and the item the count is taken again, and
    /// a count that is not the one seen is an opening sent again, which reads and records nothing; otherwise the reading is recorded in the same transaction.
    /// </summary>
    /// <param name="actor">The person who reads; the system reads no item.</param>
    /// <param name="domainId">The domain the person works in, from the session.</param>
    /// <param name="item">The item whose text is opened.</param>
    /// <param name="seen">How many readings of the item by the person the page saw.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public Task<BlockRead> OpenOnceAsync(ContentActor actor, int domainId, long item, long seen, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(item);
        return RetriedAsync(actor, domainId, [item], seen, cancellationToken);
    }

    // Another writer of the chain is a passing conflict, which recorded nothing, and not a refusal of the block.
    private Task<BlockRead> RetriedAsync(ContentActor actor, int domainId, IReadOnlyList<long> items, long? seen, CancellationToken cancellationToken) =>
        ConflictRetry.RunAsync(
            () => OpeningAsync(actor, domainId, items, seen, cancellationToken), read => read.Refusal?.Outcome == CustodyOutcome.Conflict, RetryPlan.OfTheChain(), cancellationToken);

    private async Task<BlockRead> OpeningAsync(ContentActor actor, int domainId, IReadOnlyList<long> items, long? seen, CancellationToken cancellationToken)
    {
        var person = actor.Author.PersonId ?? throw new ArgumentException("Only a person reads a block, under a grant.", nameof(actor));

        // Read committed when the count is taken again: once the lock is let go, the count sees the reading the opening that held it committed.
        var isolation = seen is null ? IsolationLevel.Serializable : IsolationLevel.ReadCommitted;
        var transaction = await ContentTransaction.BeginAsync(dataSource, actor, domainId, isolation, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            if (await DomainGrantRegistry.InForceWithTermAsync(transaction.CreateCommand, person, domainId, cancellationToken).ConfigureAwait(false) is not { } grant)
            {
                return new BlockRead { Outcome = ContentReadOutcome.WithoutGrant };
            }

            if (seen is { } counted && await CountedUnderLockAsync(transaction, person, items[0], cancellationToken).ConfigureAwait(false) != counted)
            {
                return new BlockRead { Outcome = ContentReadOutcome.Repeated };
            }

            try
            {
                return await RecordedAsync(transaction, new Opening(actor, domainId, grant), items, cancellationToken).ConfigureAwait(false);
            }
            catch (PostgresException failed) when (failed.SqlState == PostgresErrorCodes.SerializationFailure)
            {
                return new BlockRead { Outcome = ContentReadOutcome.NotRecorded, Refusal = CustodyRefusals.Conflict() };
            }
        }
    }

    private static async Task<long> CountedUnderLockAsync(ContentTransaction transaction, long person, long item, CancellationToken cancellationToken)
    {
        var locking = transaction.CreateCommand(PairLock);
        await using (locking.ConfigureAwait(false))
        {
            _ = locking.Parameters.Add(new NpgsqlParameter("person", NpgsqlDbType.Bigint) { Value = person });
            _ = locking.Parameters.Add(new NpgsqlParameter("item", NpgsqlDbType.Bigint) { Value = item });
            _ = await locking.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        var counting = transaction.CreateCommand(ContentQueries.ReadItemReadings);
        await using (counting.ConfigureAwait(false))
        {
            _ = counting.Parameters.Add(new NpgsqlParameter("id", NpgsqlDbType.Bigint) { Value = item });
            _ = counting.Parameters.Add(new NpgsqlParameter("person", NpgsqlDbType.Bigint) { Value = person });
            return (long?)await counting.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) ?? 0;
        }
    }

    private async Task<BlockRead> RecordedAsync(ContentTransaction transaction, Opening opening, IReadOnlyList<long> items, CancellationToken cancellationToken)
    {
        var rows = new List<StoredText>(items.Count);
        foreach (var item in items)
        {
            if (await StoredAsync(transaction, item, cancellationToken).ConfigureAwait(false) is not { } row)
            {
                return new BlockRead { Outcome = ContentReadOutcome.NotFound };
            }

            if (row.Opens && await RefusedAsync(transaction, opening, row, cancellationToken).ConfigureAwait(false) is { } refused)
            {
                return refused;
            }

            rows.Add(row);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return new BlockRead { Outcome = ContentReadOutcome.Read, Term = opening.Grant.Term, Items = [.. rows.Select(row => Opened(opening.DomainId, row))] };
    }

    // What is sealed under a key whose loss was declared, or a label not loaded, is refused before anything is recorded; then the reading is recorded, or the chain refuses it.
    private async Task<BlockRead?> RefusedAsync(ContentTransaction transaction, Opening opening, StoredText row, CancellationToken cancellationToken)
    {
        if (await SealedValueRefusal.OfAsync(dataSource, protectedContent, row.Envelope!, row.Key!, cancellationToken).ConfigureAwait(false) is { } sealedRefusal)
        {
            return new BlockRead { Outcome = sealedRefusal.Outcome, Label = sealedRefusal.Label };
        }

        var pending = CustodyEvent.Of(opening.Actor.Author, new CustodyItem(CustodyItemKind.ItemText, row.Id), CustodyStep.PseudonymizedTextRead, CustodyReason.ContentRead)
            .UnderGrant(opening.Grant.Id);
        var recorded = await CustodyAppend.AppendAsync(transaction.AsCustodyScope(), pending, cancellationToken).ConfigureAwait(false);
        return recorded.Outcome == CustodyOutcome.Appended ? null : new BlockRead { Outcome = ContentReadOutcome.NotRecorded, Refusal = recorded };
    }

    private static async Task<StoredText?> StoredAsync(ContentTransaction transaction, long item, CancellationToken cancellationToken)
    {
        var command = transaction.CreateCommand(ContentQueries.ReadPseudonymizedText);
        await using (command.ConfigureAwait(false))
        {
            _ = command.Parameters.Add(new NpgsqlParameter("id", NpgsqlDbType.Bigint) { Value = item });
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                return await reader.ReadAsync(cancellationToken).ConfigureAwait(false) ? StoredOf(item, reader) : null;
            }
        }
    }

    // The reading of the pseudonymized text selects the text, whether the item was emptied, the key, the form received, the losses and whether it is not cleared.
    private static StoredText StoredOf(long item, NpgsqlDataReader reader)
    {
        var held = !reader.IsDBNull(0);
        return new StoredText(item, held ? (byte[])reader.GetValue(0) : null, held ? new ContentKey(reader.GetInt32(2), (byte[])reader.GetValue(3)) : null, reader.GetBoolean(1), reader.GetBoolean(6));
    }

    private ContentReadResult Opened(int domainId, StoredText row) => row switch
    {
        { Opens: true } => new ContentReadResult
        {
            Outcome = ContentReadOutcome.Read,
            RowId = row.Id,
            Text = protectedContent.Open(ContentColumns.PseudonymizedText, domainId, row.Envelope!, row.Key!),
        },
        { Emptied: true } => new ContentReadResult { Outcome = ContentReadOutcome.Emptied, RowId = row.Id },
        { Withheld: true, Envelope: not null } => new ContentReadResult { Outcome = ContentReadOutcome.Withheld, RowId = row.Id },
        _ => new ContentReadResult { Outcome = ContentReadOutcome.Empty, RowId = row.Id },
    };

    private sealed record Opening(ContentActor Actor, int DomainId, GrantInForce Grant);

    private sealed record StoredText(long Id, byte[]? Envelope, ContentKey? Key, bool Emptied, bool Withheld)
    {
        public bool Opens => Envelope is not null && !Emptied && !Withheld;
    }
}
