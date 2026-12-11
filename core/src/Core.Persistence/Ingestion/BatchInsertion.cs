using Core.Persistence.Content;
using Core.Persistence.Custody.Chain;
using Npgsql;
using NpgsqlTypes;

namespace Core.Persistence.Ingestion;

/// <summary>Writes the rows of a batch at its opening: the batch, with its receipt and the state of its origin, and the origin sealed when declared, in one transaction.</summary>
internal static class BatchInsertion
{
    internal static async Task<long> InsertAsync(CustodyScope scope, BatchOpening opening, CancellationToken cancellationToken)
    {
        var batch = await InsertBatchAsync(scope, opening, cancellationToken).ConfigureAwait(false);
        if (opening.Origin is { Content: { } content, Key: { } key })
        {
            await InsertOriginAsync(scope, opening.DomainId, batch, content.Envelope, key, cancellationToken).ConfigureAwait(false);
        }

        return batch;
    }

    private static async Task<long> InsertBatchAsync(CustodyScope scope, BatchOpening opening, CancellationToken cancellationToken)
    {
        var command = scope.CreateCommand(ContentQueries.InsertIngestionBatch);
        await using (command.ConfigureAwait(false))
        {
            _ = command.Parameters.Add(new NpgsqlParameter("domain", NpgsqlDbType.Integer) { Value = opening.DomainId });
            _ = command.Parameters.Add(new NpgsqlParameter("author", NpgsqlDbType.Bigint) { Value = opening.AuthorId });
            _ = command.Parameters.Add(new NpgsqlParameter("condition", NpgsqlDbType.Text) { Value = opening.Condition });
            _ = command.Parameters.Add(Nullable("submission", NpgsqlDbType.Text, opening.Receipt?.Submission));
            _ = command.Parameters.Add(Nullable("bytes", NpgsqlDbType.Bigint, opening.Receipt?.Bytes));
            _ = command.Parameters.Add(Nullable("digest", NpgsqlDbType.Text, opening.Receipt?.Digest));
            _ = command.Parameters.Add(Nullable("warning", NpgsqlDbType.Text, opening.Receipt?.Warning));
            _ = command.Parameters.Add(Nullable("origin", NpgsqlDbType.Text, opening.Origin?.State));
            _ = command.Parameters.Add(Nullable("form", NpgsqlDbType.Text, opening.DeclaredForm));
            _ = command.Parameters.Add(Nullable("source", NpgsqlDbType.Text, opening.SourceForm));
            _ = command.Parameters.Add(Nullable("algorithm", NpgsqlDbType.Text, opening.Receipt?.Declared?.Algorithm));
            _ = command.Parameters.Add(Nullable("declared", NpgsqlDbType.Text, opening.Receipt?.Declared?.Value));
            return (long)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
        }
    }

    private static async Task InsertOriginAsync(
        CustodyScope scope, int domainId, long batch, ReadOnlyMemory<byte> envelope, ContentKey key, CancellationToken cancellationToken)
    {
        var command = scope.CreateCommand(ContentQueries.InsertBatchOrigin);
        await using (command.ConfigureAwait(false))
        {
            _ = command.Parameters.Add(new NpgsqlParameter("domain", NpgsqlDbType.Integer) { Value = domainId });
            _ = command.Parameters.Add(new NpgsqlParameter("batch", NpgsqlDbType.Bigint) { Value = batch });
            _ = command.Parameters.Add(new NpgsqlParameter("origin", NpgsqlDbType.Bytea) { Value = envelope.ToArray() });
            _ = command.Parameters.Add(new NpgsqlParameter("epoch", NpgsqlDbType.Integer) { Value = key.Epoch });
            _ = command.Parameters.Add(new NpgsqlParameter("wrapped", NpgsqlDbType.Bytea) { Value = key.Wrapped.ToArray() });
            _ = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private static NpgsqlParameter Nullable(string name, NpgsqlDbType type, object? value) => new(name, type) { Value = value ?? DBNull.Value };
}
