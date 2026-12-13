using System.Data.Common;
using Core.Persistence.Custody.Chain;
using Core.Persistence.People;
using Npgsql;
using NpgsqlTypes;

namespace Core.Persistence.Domains;

/// <summary>The rows of the writings of <see cref="DomainGrantRegistry"/>: the statement over its target, inside the transaction of the chain, and why the database refused it.</summary>
internal static class DomainGrantRows
{
    private const int PersonColumn = 0;
    private const int DomainColumn = 1;
    private const int FutureColumn = 2;
    private const int ChangedColumn = 3;
    private const int DomainlessColumn = 4;
    private const int SelfColumn = 5;
    private const int RenewedColumn = 6;
    private const int TermColumn = 7;

    internal static async Task<(DomainGrantOutcome Outcome, (long Old, long New, string Term)? Row)> RenewRowAsync(CustodyScope scope, DomainGrantTarget target, CancellationToken cancellationToken)
    {
        var command = Command(scope, DomainGrantStatements.Renew, target);
        await using (command.ConfigureAwait(false))
        {
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                _ = await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
                _ = await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
                return await reader.IsDBNullAsync(RenewedColumn, cancellationToken).ConfigureAwait(false)
                    ? (RefusalOf(reader, DomainGrantOutcome.Renewed), null)
                    : (DomainGrantOutcome.Renewed, (reader.GetInt64(ChangedColumn), reader.GetInt64(RenewedColumn), reader.GetString(TermColumn)));
            }
        }
    }

    private static NpgsqlCommand Command(CustodyScope scope, string statement, DomainGrantTarget target)
    {
        var command = scope.CreateCommand(statement);
        PersonQueries.Add(command, "person", NpgsqlDbType.Text, target.Person);
        PersonQueries.Add(command, "domain", NpgsqlDbType.Text, target.Domain);
        PersonQueries.Add(command, "by", NpgsqlDbType.Bigint, target.By);
        PersonQueries.Add(command, "grant", NpgsqlDbType.Bigint, target.Grant);
        if (target.Until is { } until)
        {
            PersonQueries.Add(command, "until", NpgsqlDbType.Date, until);
        }

        if (target.Terms is { } terms)
        {
            PersonQueries.Add(command, "until", NpgsqlDbType.Date, terms.Until);
            PersonQueries.Add(command, "purpose", NpgsqlDbType.Text, terms.Purpose);
            PersonQueries.Add(command, "term", NpgsqlDbType.Text, terms.TermReference);
            PersonQueries.Add(command, "function", NpgsqlDbType.Text, terms.Function);
            PersonQueries.Add(command, "administration", NpgsqlDbType.Text, PersonFunctions.Administration);
            PersonQueries.Add(command, "audit", NpgsqlDbType.Text, PersonFunctions.Audit);
        }

        return command;
    }

    internal static async Task<(DomainGrantOutcome Outcome, long? GrantId)> RowAsync(CustodyScope scope, string statement, DomainGrantTarget target, DomainGrantOutcome done, CancellationToken cancellationToken)
    {
        var command = Command(scope, statement, target);
        await using (command.ConfigureAwait(false))
        {
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                _ = await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
                _ = await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
                return await reader.IsDBNullAsync(ChangedColumn, cancellationToken).ConfigureAwait(false)
                    ? (RefusalOf(reader, done), null)
                    : (done, reader.GetInt64(ChangedColumn));
            }
        }
    }

    private static DomainGrantOutcome RefusalOf(DbDataReader row, DomainGrantOutcome attempted)
    {
        if (!row.GetBoolean(PersonColumn))
        {
            return DomainGrantOutcome.PersonUnknown;
        }

        if (row.GetBoolean(DomainlessColumn))
        {
            return DomainGrantOutcome.FunctionWithoutDomain;
        }

        if (row.GetBoolean(SelfColumn))
        {
            return DomainGrantOutcome.ToSelf;
        }

        if (!row.GetBoolean(DomainColumn))
        {
            return DomainGrantOutcome.DomainUnknown;
        }

        if (!row.GetBoolean(FutureColumn))
        {
            return DomainGrantOutcome.DayPast;
        }

        return attempted == DomainGrantOutcome.Granted ? DomainGrantOutcome.AlreadyGranted : DomainGrantOutcome.NotGranted;
    }
}

/// <summary>What a writing acts on: the person and the domain, the terms of a grant, the person who acts, none for the command, the last day of a renewal and the grant a revocation by the screen acts on.</summary>
internal sealed record DomainGrantTarget(string Person, string Domain, DomainGrantTerms? Terms, long? By, DateOnly? Until = null, long? Grant = null);
