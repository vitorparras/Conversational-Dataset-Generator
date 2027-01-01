using Npgsql;
using NpgsqlTypes;

namespace Core.Persistence.Content.Reading;

/// <summary>
/// Counts the readings of the pseudonymized text of an item a person made, as the chain recorded them, so that a page can tell a reading asked again from the one it showed.
/// It reads the chain and the list of the items of the domain, never the table of the texts.
/// </summary>
public sealed class ItemReadings
{
    private const string DeclaredDomain = "SELECT public.declared_domain()";

    private readonly NpgsqlDataSource dataSource;

    /// <summary>The count goes through the data source built with the application's credential.</summary>
    /// <param name="dataSource">The source of the connections.</param>
    public ItemReadings(NpgsqlDataSource dataSource)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        this.dataSource = dataSource;
    }

    /// <summary>How many times the person who reads opened the pseudonymized text of the item; null when the domain is closed to the person, by a grant lost or a person inactive, which is not a count of zero.</summary>
    /// <param name="actor">The person who reads, whose readings are counted.</param>
    /// <param name="domainId">The identifier of the domain of the item.</param>
    /// <param name="itemId">The identifier of the item in <c>content.item_text</c>.</param>
    /// <param name="cancellationToken">Cancels the count.</param>
    public async Task<long?> CountAsync(ContentActor actor, int domainId, long itemId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(domainId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(itemId);
        var person = actor.Author.PersonId ?? throw new ArgumentException("Only a person reads the text of an item.", nameof(actor));
        var transaction = await ContentTransaction.BeginAsync(dataSource, actor, domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var command = transaction.CreateCommand(ContentQueries.ReadItemReadings);
            await using (command.ConfigureAwait(false))
            {
                _ = command.Parameters.Add(new NpgsqlParameter("id", NpgsqlDbType.Bigint) { Value = itemId });
                _ = command.Parameters.Add(new NpgsqlParameter("person", NpgsqlDbType.Bigint) { Value = person });
                return await CountedAsync(transaction, command, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>How many times the person who reads opened the pseudonymized texts of the items given since they last recorded the target, all of them counted
    /// together; null when the domain is closed to the person, by a grant lost or a person inactive, which is not a count of zero.</summary>
    /// <param name="actor">The person who reads, whose readings are counted.</param>
    /// <param name="domainId">The identifier of the domain of the items.</param>
    /// <param name="itemIds">The identifiers of the items in <c>content.item_text</c>.</param>
    /// <param name="targetId">The item being annotated.</param>
    /// <param name="cancellationToken">Cancels the count.</param>
    public async Task<long?> CountAsync(ContentActor actor, int domainId, IReadOnlyList<long> itemIds, long targetId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(itemIds);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(domainId);
        var person = actor.Author.PersonId ?? throw new ArgumentException("Only a person reads the text of an item.", nameof(actor));
        var transaction = await ContentTransaction.BeginAsync(dataSource, actor, domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var command = transaction.CreateCommand(ContentQueries.ReadMaterialReadings);
            await using (command.ConfigureAwait(false))
            {
                _ = command.Parameters.Add(new NpgsqlParameter("ids", (NpgsqlDbType)((int)NpgsqlDbType.Array + (int)NpgsqlDbType.Bigint)) { Value = itemIds.ToArray() });
                _ = command.Parameters.Add(new NpgsqlParameter("target", NpgsqlDbType.Bigint) { Value = targetId });
                _ = command.Parameters.Add(new NpgsqlParameter("person", NpgsqlDbType.Bigint) { Value = person });
                return await CountedAsync(transaction, command, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    // The query brings no row both for who never read and for who lost the domain. The domain is asked after it, so that one lost in between is told as lost.
    private static async Task<long?> CountedAsync(ContentTransaction transaction, NpgsqlCommand count, CancellationToken cancellationToken)
    {
        if (await count.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is long counted)
        {
            return counted;
        }

        var asking = transaction.CreateCommand(DeclaredDomain);
        await using (asking.ConfigureAwait(false))
        {
            return await asking.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is int ? 0 : null;
        }
    }
}
