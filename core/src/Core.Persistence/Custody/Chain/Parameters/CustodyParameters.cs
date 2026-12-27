using Npgsql;
using NpgsqlTypes;

namespace Core.Persistence.Custody.Chain.Parameters;

/// <summary>The parameters of the statement that adds an event: what the event holds, bound by name and type, with the absent ones as database nulls.</summary>
internal static class CustodyParameters
{
    internal static void Bind(NpgsqlParameterCollection parameters, CustodyEvent pending)
    {
        _ = parameters.AddWithValue("actor", NpgsqlDbType.Bigint, Optional(pending.Author.PersonId));
        _ = parameters.AddWithValue("system", NpgsqlDbType.Boolean, pending.Author.PersonId is null);
        _ = parameters.AddWithValue("kind", NpgsqlDbType.Text, CustodyNames.Of(pending.Item.Kind));
        _ = parameters.AddWithValue("item", NpgsqlDbType.Bigint, pending.Item.Id);
        _ = parameters.AddWithValue("step", NpgsqlDbType.Text, CustodyNames.Of(pending.Step));
        _ = parameters.AddWithValue("reason", NpgsqlDbType.Text, CustodyNames.Of(pending.Reason));
        _ = parameters.AddWithValue("corrects", NpgsqlDbType.Bigint, Optional(pending.Corrects));
        _ = parameters.AddWithValue("reference", NpgsqlDbType.Text, (object?)pending.Reference ?? DBNull.Value);
    }

    private static object Optional(long? value) => value is { } present ? present : DBNull.Value;
}
