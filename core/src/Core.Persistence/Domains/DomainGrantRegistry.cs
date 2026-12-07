using System.Data.Common;
using Core.Persistence.People;
using Npgsql;
using NpgsqlTypes;

namespace Core.Persistence.Domains;

/// <summary>
/// The grants of domains to people: the owner credential grants and revokes, and the application reads the domains granted to a person, valid and not revoked, the oldest grant first.
/// A refusal writes nothing and says why; who granted, who revoked and when are the server's.
/// </summary>
public sealed class DomainGrantRegistry
{
    private const int PersonColumn = 0;
    private const int DomainColumn = 1;
    private const int FutureColumn = 2;
    private const int ChangedColumn = 3;

    private readonly NpgsqlDataSource dataSource;

    /// <summary>The registry over the data source given: the owner's to grant and revoke, the application's to read.</summary>
    /// <param name="dataSource">The source of the connections.</param>
    public DomainGrantRegistry(NpgsqlDataSource dataSource)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        this.dataSource = dataSource;
    }

    /// <summary>Grants the domain to the active person until the end of the day given.</summary>
    /// <param name="person">The name of the person.</param>
    /// <param name="domain">The name of the domain.</param>
    /// <param name="until">The last day the grant is valid.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    public Task<DomainGrantOutcome> GrantAsync(string person, string domain, DateOnly until, CancellationToken cancellationToken) =>
        WriteCheckedAsync(DomainGrantStatements.Grant, new Target(person, domain, until), DomainGrantOutcome.Granted, cancellationToken);

    /// <summary>Revokes the valid grant of the person in the domain.</summary>
    /// <param name="person">The name of the person.</param>
    /// <param name="domain">The name of the domain.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    public Task<DomainGrantOutcome> RevokeAsync(string person, string domain, CancellationToken cancellationToken) =>
        WriteCheckedAsync(DomainGrantStatements.Revoke, new Target(person, domain, Until: null), DomainGrantOutcome.Revoked, cancellationToken);

    /// <summary>The names of the domains granted to the person, valid and not revoked, the oldest grant first; empty when none is.</summary>
    /// <param name="personId">The identifier of the person.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<IReadOnlyList<string>> GrantedToAsync(long personId, CancellationToken cancellationToken)
    {
        var command = dataSource.CreateCommand(DomainGrantStatements.GrantedTo);
        await using (command.ConfigureAwait(false))
        {
            PersonQueries.Add(command, "person", NpgsqlDbType.Bigint, personId);
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                return await NamesAsync(reader, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private static async Task<IReadOnlyList<string>> NamesAsync(DbDataReader reader, CancellationToken cancellationToken)
    {
        var names = new List<string>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            names.Add(reader.GetString(0));
        }

        return names;
    }

    private Task<DomainGrantOutcome> WriteCheckedAsync(string statement, Target target, DomainGrantOutcome done, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target.Person);
        ArgumentNullException.ThrowIfNull(target.Domain);
        return WriteAsync(statement, target, done, cancellationToken);
    }

    private async Task<DomainGrantOutcome> WriteAsync(string statement, Target target, DomainGrantOutcome done, CancellationToken cancellationToken)
    {
        var command = dataSource.CreateCommand(statement);
        await using (command.ConfigureAwait(false))
        {
            PersonQueries.Add(command, "person", NpgsqlDbType.Text, target.Person);
            PersonQueries.Add(command, "domain", NpgsqlDbType.Text, target.Domain);
            if (target.Until is { } until)
            {
                PersonQueries.Add(command, "until", NpgsqlDbType.Date, until);
            }

            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                _ = await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
                _ = await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
                return reader.GetInt64(ChangedColumn) > 0 ? done : RefusalOf(reader.GetBoolean(PersonColumn), reader.GetBoolean(DomainColumn), reader.GetBoolean(FutureColumn), done);
            }
        }
    }

    private static DomainGrantOutcome RefusalOf(bool person, bool domain, bool future, DomainGrantOutcome attempted)
    {
        if (!person)
        {
            return DomainGrantOutcome.PersonUnknown;
        }

        if (!domain)
        {
            return DomainGrantOutcome.DomainUnknown;
        }

        if (!future)
        {
            return DomainGrantOutcome.DayPast;
        }

        return attempted == DomainGrantOutcome.Granted ? DomainGrantOutcome.AlreadyGranted : DomainGrantOutcome.NotGranted;
    }

    private sealed record Target(string Person, string Domain, DateOnly? Until);
}
