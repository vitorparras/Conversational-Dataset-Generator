using System.Data;
using Core.Persistence.Content.Sealing;
using Core.Persistence.Content.Writing;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain.Append;
using Core.Persistence.Domains;
using Npgsql;
using NpgsqlTypes;

namespace Core.Persistence.Content.Reading;

/// <summary>
/// The reading of a material by blocks (issue 126): its outline, read without a word of it and without a read of the table of the texts, and the opening of a block of its items,
/// all or nothing in one transaction. Each item is read by a statement of its own and its reading recorded in the chain under the grant of the person, so that the server's log and
/// the chain count it alike; a block the chain refuses for one item opens none and records none, and no text is opened before the transaction commits.
/// </summary>
public sealed class MaterialReader
{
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

    /// <summary>The outline of the material of the item, or null when the item is not of an accepted batch of the domain.</summary>
    /// <param name="actor">Who reads.</param>
    /// <param name="domainId">The domain the person works in, from the session.</param>
    /// <param name="itemId">The item whose material is read.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<MaterialOutline?> OutlineAsync(ContentActor actor, int domainId, long itemId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var transaction = await ContentTransaction.BeginAsync(dataSource, actor, domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var command = transaction.CreateCommand(ContentQueries.ReadMaterialOutline);
            await using (command.ConfigureAwait(false))
            {
                _ = command.Parameters.Add(new NpgsqlParameter("item", NpgsqlDbType.Bigint) { Value = itemId });
                return await OutlineOfAsync(command, itemId, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Opens the pseudonymized text of each item given, all or nothing, the person reading under the grant in force in the domain.</summary>
    /// <param name="actor">The person who reads; the system reads no block.</param>
    /// <param name="domainId">The domain the person works in, from the session.</param>
    /// <param name="items">The items of the block, in the order they are shown.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<BlockRead> OpenAsync(ContentActor actor, int domainId, IReadOnlyList<long> items, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(items);
        var person = actor.Author.PersonId ?? throw new ArgumentException("Only a person reads a block, under a grant.", nameof(actor));
        var transaction = await ContentTransaction.BeginAsync(dataSource, actor, domainId, IsolationLevel.Serializable, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            if (await DomainGrantRegistry.InForceWithTermAsync(transaction.CreateCommand, person, domainId, cancellationToken).ConfigureAwait(false) is not { } grant)
            {
                return new BlockRead { Outcome = ContentReadOutcome.WithoutGrant };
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

    private static async Task<MaterialOutline?> OutlineOfAsync(NpgsqlCommand command, long itemId, CancellationToken cancellationToken)
    {
        var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        await using (reader.ConfigureAwait(false))
        {
            var parts = new List<MaterialPart>();
            long batch = 0;
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                batch = reader.GetInt64(1);
                parts.Add(PartOf(reader));
            }

            return parts.Exists(part => part.ItemId == itemId) ? new MaterialOutline(batch, parts) : null;
        }
    }

    // The outline selects the item, its batch, its form, the four of its structure and whether it was emptied.
    private static MaterialPart PartOf(NpgsqlDataReader reader) =>
        new(reader.GetInt64(0), reader.IsDBNull(2) ? null : reader.GetString(2), StructureOf(reader), reader.GetBoolean(7));

    private static ItemStructure? StructureOf(NpgsqlDataReader reader)
    {
        if (reader.IsDBNull(3))
        {
            return null;
        }

        int? repliesTo = reader.IsDBNull(4) ? null : reader.GetInt32(4);
        DateTimeOffset? saidAt = reader.IsDBNull(5) ? null : reader.GetFieldValue<DateTimeOffset>(5);
        return new ItemStructure(reader.GetInt32(3), repliesTo, saidAt, reader.IsDBNull(6) ? null : reader.GetString(6));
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
            Outcome = ContentReadOutcome.Read, RowId = row.Id, Text = protectedContent.Open(ContentColumns.PseudonymizedText, domainId, row.Envelope!, row.Key!),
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
