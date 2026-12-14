using Core.Persistence.Content.Writing;
using Npgsql;
using NpgsqlTypes;

namespace Core.Persistence.Content.Reading;

/// <summary>
/// The outline of the material an item belongs to (issue 126): its items, their forms and where each stands, read from the listing of the items and never from the table of the
/// texts, so that no word of the material is read and the server's log counts no reading the chain does not hold.
/// </summary>
public sealed class MaterialOutlineReader
{
    private readonly NpgsqlDataSource dataSource;

    /// <summary>The reader over the database.</summary>
    /// <param name="dataSource">The database the outline is read from.</param>
    public MaterialOutlineReader(NpgsqlDataSource dataSource)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        this.dataSource = dataSource;
    }

    /// <summary>The outline of the material of the item, or null when the item is not of an accepted batch of the domain.</summary>
    /// <param name="actor">Who reads.</param>
    /// <param name="domainId">The domain the person works in, from the session.</param>
    /// <param name="itemId">The item whose material is read.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<MaterialOutline?> ReadAsync(ContentActor actor, int domainId, long itemId, CancellationToken cancellationToken)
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
}
