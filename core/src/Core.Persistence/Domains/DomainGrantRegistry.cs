using System.Data.Common;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.People;
using Npgsql;
using NpgsqlTypes;

namespace Core.Persistence.Domains;

/// <summary>
/// The grants of domains to people: the owner credential grants and revokes, each with its event in the chain of custody and in the same transaction, and the application reads the
/// domains granted to a person, valid and not revoked, the oldest grant first. A refusal writes nothing, neither the grant nor the event, and says why; who granted, who revoked and when
/// are the server's.
/// </summary>
public sealed class DomainGrantRegistry
{
    private const int PersonColumn = 0;
    private const int DomainColumn = 1;
    private const int FutureColumn = 2;
    private const int ChangedColumn = 3;
    private const int DomainlessColumn = 4;

    private static readonly RetryPlan Retries = RetryPlan.Fixed(5, TimeSpan.FromMilliseconds(100));

    private readonly NpgsqlDataSource dataSource;

    /// <summary>The registry over the data source given: the owner's to grant and revoke, the application's to read.</summary>
    /// <param name="dataSource">The source of the connections.</param>
    public DomainGrantRegistry(NpgsqlDataSource dataSource)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        this.dataSource = dataSource;
    }

    /// <summary>Grants the domain to the active person until the end of the day given, with the purpose, the term and the function declared.</summary>
    /// <param name="person">The name of the person.</param>
    /// <param name="domain">The name of the domain.</param>
    /// <param name="terms">The last day the grant is valid, its purpose, the reference to the term and the function held in the domain.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    public Task<DomainGrantOutcome> GrantAsync(string person, string domain, DomainGrantTerms terms, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(terms);
        return terms.Hold
            ? WriteCheckedAsync(DomainGrantStatements.Grant, new Target(person, domain, terms), DomainGrantOutcome.Granted, cancellationToken)
            : Task.FromResult(DomainGrantOutcome.TermsInvalid);
    }

    /// <summary>Revokes the valid grant of the person in the domain.</summary>
    /// <param name="person">The name of the person.</param>
    /// <param name="domain">The name of the domain.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    public Task<DomainGrantOutcome> RevokeAsync(string person, string domain, CancellationToken cancellationToken) =>
        WriteCheckedAsync(DomainGrantStatements.Revoke, new Target(person, domain, Terms: null), DomainGrantOutcome.Revoked, cancellationToken);

    /// <summary>The domains granted to the person, valid and not revoked, each with the function held there, the oldest grant first; empty when none is.</summary>
    /// <param name="personId">The identifier of the person.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<IReadOnlyList<GrantedDomain>> GrantedToAsync(long personId, CancellationToken cancellationToken)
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

    /// <summary>The number of the grant of the person valid in the domain now, read in the transaction of the reading it allows; null without one.</summary>
    /// <param name="commandOf">Makes a command in the transaction of the reading.</param>
    /// <param name="personId">Who reads.</param>
    /// <param name="domainId">The domain read.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    internal static async Task<long?> InForceAsync(Func<string, NpgsqlCommand> commandOf, long personId, int domainId, CancellationToken cancellationToken)
    {
        var command = commandOf(DomainGrantStatements.InForce);
        await using (command.ConfigureAwait(false))
        {
            PersonQueries.Add(command, "person", NpgsqlDbType.Bigint, personId);
            PersonQueries.Add(command, "domain", NpgsqlDbType.Integer, domainId);
            return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as long?;
        }
    }

    private static async Task<IReadOnlyList<GrantedDomain>> NamesAsync(DbDataReader reader, CancellationToken cancellationToken)
    {
        var names = new List<GrantedDomain>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            names.Add(new GrantedDomain(reader.GetString(0), reader.GetString(1)));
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
        var attempt = await ConflictRetry.RunAsync(
            () => OnceAsync(statement, target, done, cancellationToken), made => made.Chain == CustodyOutcome.Conflict, Retries, cancellationToken).ConfigureAwait(false);
        return attempt.Outcome;
    }

    /// <summary>One transaction: the grant or the revocation, then its event; the refusal of either leaves nothing written.</summary>
    private async Task<Attempt> OnceAsync(string statement, Target target, DomainGrantOutcome done, CancellationToken cancellationToken)
    {
        var refusal = done;
        var chain = await CustodyTransaction.AppendAfterAsync(
            dataSource,
            async scope =>
            {
                var (outcome, grantId) = await RowAsync(scope, statement, target, done, cancellationToken).ConfigureAwait(false);
                refusal = outcome;
                return grantId is { } id ? EventOf(id, target) : null;
            },
            cancellationToken).ConfigureAwait(false);
        if (chain is null)
        {
            return new Attempt(refusal, Chain: null);
        }

        return new Attempt(chain.Outcome == CustodyOutcome.Appended ? done : DomainGrantOutcome.ChainRefused, chain.Outcome);
    }

    private static CustodyEvent EventOf(long grantId, Target target) =>
        target.Terms is { } terms ? CustodyEvent.DomainGranted(grantId, terms.TermReference) : CustodyEvent.DomainGrantRevoked(grantId);

    private static async Task<(DomainGrantOutcome Outcome, long? GrantId)> RowAsync(CustodyScope scope, string statement, Target target, DomainGrantOutcome done, CancellationToken cancellationToken)
    {
        var command = scope.CreateCommand(statement);
        await using (command.ConfigureAwait(false))
        {
            PersonQueries.Add(command, "person", NpgsqlDbType.Text, target.Person);
            PersonQueries.Add(command, "domain", NpgsqlDbType.Text, target.Domain);
            if (target.Terms is { } terms)
            {
                PersonQueries.Add(command, "until", NpgsqlDbType.Date, terms.Until);
                PersonQueries.Add(command, "purpose", NpgsqlDbType.Text, terms.Purpose);
                PersonQueries.Add(command, "term", NpgsqlDbType.Text, terms.TermReference);
                PersonQueries.Add(command, "function", NpgsqlDbType.Text, terms.Function);
                PersonQueries.Add(command, "administration", NpgsqlDbType.Text, PersonFunctions.Administration);
                PersonQueries.Add(command, "audit", NpgsqlDbType.Text, PersonFunctions.Audit);
            }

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

    private sealed record Target(string Person, string Domain, DomainGrantTerms? Terms);

    /// <summary>How one attempt ended, and what the chain answered when the change reached it.</summary>
    private sealed record Attempt(DomainGrantOutcome Outcome, CustodyOutcome? Chain);
}
