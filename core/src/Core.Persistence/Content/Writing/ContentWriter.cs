using System.Data;
using System.Runtime.ExceptionServices;
using Core.Persistence.Content.Sealing;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain.Append;
using Core.Persistence.Ingestion;
using Npgsql;
using NpgsqlTypes;

namespace Core.Persistence.Content.Writing;

/// <summary>
/// Adds content to the database, and is the only way to: what a protected column receives is sealed here for the domain of the row, so the
/// database never holds the text of a protected column in clear.
/// </summary>
public sealed partial class ContentWriter
{
    /// <summary>
    /// How many times a map is written when the database serializes it behind an emptying that committed first, the next attempt finding the item emptied and refused; and how many
    /// times an item is written when the event of its clearance meets another writing at the same link of the chain.
    /// </summary>
    private static readonly RetryPlan MapAttempts = RetryPlan.OfTheChain();

    private const NpgsqlDbType IntegerArray = (NpgsqlDbType)((int)NpgsqlDbType.Array + (int)NpgsqlDbType.Integer);

    private readonly NpgsqlDataSource dataSource;
    private readonly ProtectedContent protectedContent;

    /// <summary>The writer over the database and the sealing of the installation.</summary>
    /// <param name="dataSource">The database the content is written to.</param>
    /// <param name="protectedContent">Seals what a protected column receives.</param>
    public ContentWriter(NpgsqlDataSource dataSource, ProtectedContent protectedContent)
    {
        this.dataSource = dataSource;
        this.protectedContent = protectedContent;
    }

    /// <summary>Adds an item to a batch of the domain, which must be open, and answers its identifier.</summary>
    /// <param name="writer">Who the transaction of the writing acts for.</param>
    /// <param name="domainId">The domain the item belongs to.</param>
    /// <param name="batchId">The batch the item comes in with; the database refuses a batch that is not open, or that is of another domain.</param>
    /// <param name="item">The texts of the item.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    public Task<long> AddItemTextAsync(ContentActor writer, int domainId, long batchId, NewItemText item, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(item);
        return AddItemAsync(writer, domainId, batchId, item, cancellationToken);
    }

    /// <summary>Adds the map that reverses the pseudonyms of an item of the domain, in the batch of the item, and answers its identifier.</summary>
    /// <param name="writer">Who the transaction of the writing acts for.</param>
    /// <param name="domainId">The domain of the item and of the map.</param>
    /// <param name="map">The batch, the item the map belongs to and what each pseudonym replaced.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    internal Task<long> AddReversalMapAsync(ContentActor writer, int domainId, NewReversalMap map, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(map.Entries);
        return AddMapAsync(writer, domainId, map, cancellationToken);
    }

    private async Task<long> AddItemAsync(ContentActor writer, int domainId, long batchId, NewItemText item, CancellationToken cancellationToken)
    {
        using var sealing = protectedContent.Begin(ContentColumns.ItemKey, domainId);
        var insertion = new Insertion(ContentQueries.InsertItemText, ItemParameters(batchId, item, sealing), IsolationLevel.ReadCommitted) { ClearedFor = item.Sanitization?.Version };
        return await InsertAsync(writer, domainId, insertion, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The texts of the item sealed once, and the parameters of its row made anew for each attempt, since a parameter belongs to one command.</summary>
    private static Func<NpgsqlParameter[]> ItemParameters(long batchId, NewItemText item, ItemSealing sealing)
    {
        // Only a marker the map holds for an author goes in clear, so that no name can take its place.
        if (item.Structure?.AuthorMarker is { } author && item.Map?.Any(entry => entry.Author && string.Equals(entry.Marker, author, StringComparison.Ordinal)) != true)
        {
            throw new ArgumentException("The author of the item is not a marker its map holds for an author.", nameof(item));
        }

        var raw = sealing.Seal(ContentColumns.RawText, item.Raw);
        var sanitized = sealing.SealIfAny(ContentColumns.SanitizedText, item.Sanitization?.Text);
        var trail = sealing.SealIfAny(ContentColumns.SanitizationTrail, item.Sanitization?.Trail);
        var occurrences = sealing.SealIfAny(ContentColumns.Occurrences, item.Occurrences is null ? null : OccurrenceJson.Write(item.Occurrences));
        var pseudonymized = sealing.SealIfAny(ContentColumns.PseudonymizedText, item.Pseudonymized);
        return () =>
        [
            Batch(batchId), Bytes("raw", raw), Bytes("sanitized", sanitized), Bytes("occurrences", occurrences), Bytes("pseudonymized", pseudonymized),
            .. KeyOf(sealing), .. Declared(item.Accommodation), .. Counted(item.Occurrences), .. Sanitized(item.Sanitization, trail),
            Text("model", item.ModelVersion), Text("contract", item.ContractVersion), .. Placed(item.Structure),
        ];
    }

    private static IEnumerable<NpgsqlParameter> Placed(ItemStructure? structure)
    {
        yield return new NpgsqlParameter("position", NpgsqlDbType.Integer) { Value = (object?)structure?.Position ?? DBNull.Value };
        yield return new NpgsqlParameter("replies_to", NpgsqlDbType.Integer) { Value = (object?)structure?.RepliesTo ?? DBNull.Value };
        yield return new NpgsqlParameter("said_at", NpgsqlDbType.TimestampTz) { Value = (object?)structure?.SaidAt?.ToUniversalTime() ?? DBNull.Value };
        yield return Text("author_marker", structure?.AuthorMarker);
    }

    private static IEnumerable<NpgsqlParameter> Declared(ItemAccommodation? accommodation)
    {
        yield return Text("accommodated", accommodation?.Form);
        yield return new NpgsqlParameter("losses", NpgsqlDbType.Text) { Value = accommodation is null ? string.Empty : string.Join(',', accommodation.Losses) };
    }

    private static IEnumerable<NpgsqlParameter> Sanitized(ItemSanitization? sanitization, SealedContent? trail)
    {
        yield return Text("version", sanitization?.Version);
        yield return Text("steps", sanitization?.Steps);
        yield return Bytes("trail", trail);
        yield return Integers("counts", sanitization?.Counts);
        yield return Integers("untreated", sanitization?.Untreated);
    }

    private static IEnumerable<NpgsqlParameter> Counted(IReadOnlyList<ItemOccurrence>? occurrences)
    {
        yield return Count("removed_count", occurrences, OccurrenceDestination.Remove);
        yield return Count("pseudonymized_count", occurrences, OccurrenceDestination.Pseudonymize);
        yield return Count("preserved_count", occurrences, OccurrenceDestination.Preserve);
    }

    private static NpgsqlParameter Count(string name, IReadOnlyList<ItemOccurrence>? occurrences, OccurrenceDestination destination) =>
        new(name, NpgsqlDbType.Integer) { Value = occurrences?.Count(occurrence => occurrence.Destination == destination) ?? 0 };

    private async Task<long> AddMapAsync(ContentActor writer, int domainId, NewReversalMap map, CancellationToken cancellationToken)
    {
        using var sealing = protectedContent.Begin(ContentColumns.MapKey, domainId);
        var sealedEntries = sealing.Seal(ContentColumns.Entries, map.Entries);
        var insertion = new Insertion(
            ContentQueries.InsertReversalMap,
            () => [Batch(map.BatchId), new NpgsqlParameter("item", NpgsqlDbType.Bigint) { Value = map.ItemId }, Bytes("entries", sealedEntries), .. KeyOf(sealing)],
            IsolationLevel.Serializable);
        return await InsertAsync(writer, domainId, insertion, cancellationToken).ConfigureAwait(false);
    }

    private static NpgsqlParameter Batch(long batchId) => new("batch", NpgsqlDbType.Bigint) { Value = batchId };

    private static IEnumerable<NpgsqlParameter> KeyOf(ItemSealing sealing)
    {
        yield return new NpgsqlParameter("epoch", NpgsqlDbType.Integer) { Value = sealing.Stored.Epoch };
        yield return new NpgsqlParameter("wrapped", NpgsqlDbType.Bytea) { Value = sealing.Stored.Wrapped.ToArray() };
    }

    private static NpgsqlParameter Bytes(string name, SealedContent? content) =>
        new(name, NpgsqlDbType.Bytea) { Value = content is null ? DBNull.Value : content.Envelope.ToArray() };

    private static NpgsqlParameter Integers(string name, IReadOnlyList<int>? values) =>
        new(name, IntegerArray) { Value = (object?)values?.ToArray() ?? DBNull.Value };

    private static NpgsqlParameter Text(string name, string? value) =>
        new(name, NpgsqlDbType.Text) { Value = (object?)value ?? DBNull.Value };

    private Task<long> InsertAsync(ContentActor writer, int domainId, Insertion insertion, CancellationToken cancellationToken) =>
        WriteAsync(
            (writer, domainId, insertion.Isolation),
            async transaction =>
            {
                var id = (long)(await ScalarAsync(transaction, domainId, insertion.Statement, insertion.Parameters(), cancellationToken).ConfigureAwait(false))!;
                if (insertion.ClearedFor is { } version)
                {
                    await ClearAsync(transaction, domainId, id, version, cancellationToken).ConfigureAwait(false);
                }

                await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
                return id;
            },
            cancellationToken);

    /// <summary>A map is written serializable, like the emptying that reads it: the database stops one of the two, and the map is written again, finding the item emptied.</summary>
    private async Task<T> WriteAsync<T>((ContentActor Writer, int DomainId, IsolationLevel Isolation) on, Func<ContentTransaction, Task<T>> work, CancellationToken cancellationToken)
    {
        try
        {
            var (value, refused) = await ConflictRetry.RunAsync(() => AttemptAsync(on, work, cancellationToken), attempt => attempt.Refused is not null, MapAttempts, cancellationToken)
                .ConfigureAwait(false);
            refused?.Throw();
            return value!;
        }
        catch (PostgresException refused) when (WriteRefusals.Of(refused) is { } said)
        {
            throw said;
        }
    }

    /// <summary>
    /// One attempt of the writing; a refusal because another writing committed first, or because the two waited for each other, comes back, so that the next attempt sees what the other
    /// committed and writes everything again after it.
    /// </summary>
    private async Task<(T? Value, ExceptionDispatchInfo? Refused)> AttemptAsync<T>(
        (ContentActor Writer, int DomainId, IsolationLevel Isolation) on, Func<ContentTransaction, Task<T>> work, CancellationToken cancellationToken)
    {
        try
        {
            return (await InTransactionAsync(on, work, cancellationToken).ConfigureAwait(false), null);
        }
        catch (PostgresException refused) when (WriteRefusals.Conflicts(refused) || refused.SqlState == PostgresErrorCodes.DeadlockDetected)
        {
            return (default, ExceptionDispatchInfo.Capture(refused));
        }
    }

    private async Task<T> InTransactionAsync<T>((ContentActor Writer, int DomainId, IsolationLevel Isolation) on, Func<ContentTransaction, Task<T>> work, CancellationToken cancellationToken)
    {
        var transaction = await ContentTransaction.BeginAsync(dataSource, on.Writer, on.DomainId, on.Isolation, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            return await work(transaction).ConfigureAwait(false);
        }
    }

    private static async Task<object?> ScalarAsync(
        ContentTransaction transaction, int domainId, string statement, NpgsqlParameter[] parameters, CancellationToken cancellationToken)
    {
        var command = transaction.CreateCommand(statement);
        await using (command.ConfigureAwait(false))
        {
            _ = command.Parameters.Add(new NpgsqlParameter("domain", NpgsqlDbType.Integer) { Value = domainId });
            command.Parameters.AddRange(parameters);
            return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Clears the item just written for the version it was written with, by its values, in the transaction that wrote it; an item with no version is never cleared, so it is not
    /// called for one.
    /// </summary>
    private static async Task ClearAsync(ContentTransaction transaction, int domainId, long item, string version, CancellationToken cancellationToken)
    {
        _ = await ScalarAsync(transaction, domainId, ContentQueries.InsertItemClearance, [ItemOf(item), Text("version", version)], cancellationToken).ConfigureAwait(false);
        _ = await CustodyAppend.AppendOrRefuseAsync(transaction.AsCustodyScope(), CustodyEvent.ItemCleared(item), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A row to write and, when given, the version the item written is cleared for in the same transaction.</summary>
    private sealed record Insertion(string Statement, Func<NpgsqlParameter[]> Parameters, IsolationLevel Isolation)
    {
        public string? ClearedFor { get; init; }
    }
}
