using System.Data.Common;
using Core.Persistence.People;
using Npgsql;
using NpgsqlTypes;

namespace Core.Persistence.Domains;

/// <summary>The readings of <see cref="DomainGrantRegistry"/>: the domains granted to a person with the last revocation of theirs, and the grants of a domain.</summary>
internal static class DomainGrantReads
{
    internal static async Task<DomainGrantsInForce> InForceAsync(NpgsqlDataSource dataSource, long personId, CancellationToken cancellationToken)
    {
        var command = dataSource.CreateCommand(DomainGrantStatements.GrantedTo);
        await using (command.ConfigureAwait(false))
        {
            PersonQueries.Add(command, "person", NpgsqlDbType.Bigint, personId);
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                return await InForceOfAsync(reader, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    internal static async Task<IReadOnlyList<DomainGrantRecord>> HistoryAsync(NpgsqlDataSource dataSource, string domain, long except, CancellationToken cancellationToken)
    {
        var command = dataSource.CreateCommand(DomainGrantStatements.History);
        await using (command.ConfigureAwait(false))
        {
            PersonQueries.Add(command, "domain", NpgsqlDbType.Text, domain);
            PersonQueries.Add(command, "except", NpgsqlDbType.Bigint, except);
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                var records = new List<DomainGrantRecord>();
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    records.Add(new DomainGrantRecord(
                        reader.GetInt64(0), reader.GetString(1), reader.GetString(2), reader.GetFieldValue<DateTimeOffset>(3), reader.GetFieldValue<DateTimeOffset>(4),
                        reader.IsDBNull(5) ? null : reader.GetFieldValue<DateTimeOffset>(5), reader.IsDBNull(6) ? null : reader.GetString(6), reader.IsDBNull(7) ? null : reader.GetString(7), reader.GetBoolean(8)));
                }

                return records;
            }
        }
    }

    internal static async Task<IReadOnlyList<PersonGrant>> OfPersonAsync(NpgsqlDataSource dataSource, long person, CancellationToken cancellationToken)
    {
        var command = dataSource.CreateCommand(DomainGrantStatements.OfPerson);
        await using (command.ConfigureAwait(false))
        {
            PersonQueries.Add(command, "person", NpgsqlDbType.Bigint, person);
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                var grants = new List<PersonGrant>();
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    grants.Add(new PersonGrant(
                        reader.GetString(0), reader.GetString(1), reader.GetFieldValue<DateTimeOffset>(2), reader.IsDBNull(3) ? null : reader.GetFieldValue<DateTimeOffset>(3),
                        reader.IsDBNull(4) ? null : reader.GetString(4), reader.IsDBNull(5) ? null : reader.GetString(5), reader.GetBoolean(6)));
                }

                return grants;
            }
        }
    }

    private static async Task<DomainGrantsInForce> InForceOfAsync(DbDataReader reader, CancellationToken cancellationToken)
    {
        var names = new List<GrantedDomain>();
        TimeSpan? cut = null;
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            cut = reader.IsDBNull(2) ? null : reader.GetFieldValue<TimeSpan>(2);
            if (!reader.IsDBNull(0))
            {
                names.Add(new GrantedDomain(reader.GetString(0), reader.GetString(1)));
            }
        }

        return new DomainGrantsInForce(names, cut);
    }
}
