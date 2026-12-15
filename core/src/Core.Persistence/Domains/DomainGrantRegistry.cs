using Core.Persistence.Content.Assigning;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Custody.Chain.Append;
using Core.Persistence.People;
using Npgsql;
using NpgsqlTypes;

namespace Core.Persistence.Domains;

/// <summary>
/// The grants of domains to people: the owner credential grants and revokes by the command, as the system, and the application grants, renews and revokes through the screen, as the
/// person who acts (#601), each with its event in the chain of custody and in the same transaction; the application reads the domains granted to a person and the grants of a domain.
/// A refusal writes nothing, neither the grant nor the event, and says why; when the grant was written and revoked is the server's.
/// </summary>
public sealed class DomainGrantRegistry
{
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
    public Task<DomainGrantOutcome> GrantAsync(string person, string domain, DomainGrantTerms terms, CancellationToken cancellationToken) =>
        GrantAsync(new DomainGrantTarget(person, domain, terms, By: null), cancellationToken);

    /// <summary>Grants the domain as <see cref="GrantAsync(string, string, DomainGrantTerms, CancellationToken)"/> does, in the name of the person who acts, never to themselves.</summary>
    /// <param name="by">The identifier of the person who grants, the person of the session.</param>
    /// <param name="person">The name of the person granted.</param>
    /// <param name="domain">The name of the domain.</param>
    /// <param name="terms">The last day the grant is valid, its purpose, the reference to the term and the function held in the domain.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    public Task<DomainGrantOutcome> GrantAsync(long by, string person, string domain, DomainGrantTerms terms, CancellationToken cancellationToken) =>
        GrantAsync(new DomainGrantTarget(person, domain, terms, by), cancellationToken);

    /// <summary>Revokes the valid grant of the person in the domain.</summary>
    /// <param name="person">The name of the person.</param>
    /// <param name="domain">The name of the domain.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    public Task<DomainGrantOutcome> RevokeAsync(string person, string domain, CancellationToken cancellationToken) =>
        WriteCheckedAsync(DomainGrantStatements.Revoke, new DomainGrantTarget(person, domain, Terms: null, By: null), DomainGrantOutcome.Revoked, cancellationToken);

    /// <summary>
    /// Revokes the grant given, the one the person who acts saw, while it is the valid grant of the person in the domain, in the name of the person who acts, never their own; a grant
    /// renewed meanwhile is no longer valid and answers as none.
    /// </summary>
    /// <param name="by">The identifier of the person who revokes, the person of the session.</param>
    /// <param name="grant">The number of the grant seen.</param>
    /// <param name="person">The name of the person whose grant is revoked.</param>
    /// <param name="domain">The name of the domain.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    public Task<DomainGrantOutcome> RevokeAsync(long by, long grant, string person, string domain, CancellationToken cancellationToken) =>
        WriteCheckedAsync(DomainGrantStatements.Revoke, new DomainGrantTarget(person, domain, Terms: null, by, Grant: grant), DomainGrantOutcome.Revoked, cancellationToken);

    /// <summary>
    /// Renews the valid grant of the person in the domain until the end of the day given, in the name of the person who acts: the grant in force is revoked and a new one with its purpose,
    /// term and function is written, with the two events, in one transaction; the old grant stays as it was, revoked, in the history.
    /// </summary>
    /// <param name="by">The identifier of the person who renews, the person of the session.</param>
    /// <param name="person">The name of the person whose grant is renewed.</param>
    /// <param name="domain">The name of the domain.</param>
    /// <param name="until">The last day the new grant is valid.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    public async Task<DomainGrantOutcome> RenewAsync(long by, string person, string domain, DateOnly until, CancellationToken cancellationToken)
    {
        var target = new DomainGrantTarget(person, domain, Terms: null, by, until);
        var attempt = await ConflictRetry.RunAsync(() => RenewOnceAsync(target, cancellationToken), made => made.Chain == CustodyOutcome.Conflict, Retries, cancellationToken)
            .ConfigureAwait(false);
        return attempt.Outcome;
    }

    /// <summary>The domains granted to the person, valid and not revoked, each with the function held there, the oldest grant first; empty when none is.</summary>
    /// <param name="personId">The identifier of the person.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<IReadOnlyList<GrantedDomain>> GrantedToAsync(long personId, CancellationToken cancellationToken) =>
        (await InForceAsync(personId, cancellationToken).ConfigureAwait(false)).Domains;

    /// <summary>The domains granted to the person, as <see cref="GrantedToAsync"/> reads them, and the last revocation that cut an access of theirs, in one reading.</summary>
    /// <param name="personId">The identifier of the person.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public Task<DomainGrantsInForce> InForceAsync(long personId, CancellationToken cancellationToken) => DomainGrantReads.InForceAsync(dataSource, personId, cancellationToken);

    /// <summary>Every grant of the domain but those of the person given, valid, expired and revoked, the valid first; empty for a domain with none or that does not exist.</summary>
    /// <param name="domain">The name of the domain.</param>
    /// <param name="except">The identifier of the person whose grants are left out, the one who reads.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public Task<IReadOnlyList<DomainGrantRecord>> HistoryAsync(string domain, long except, CancellationToken cancellationToken) =>
        DomainGrantReads.HistoryAsync(dataSource, domain, except, cancellationToken);

    /// <summary>Every grant of the person, in force, expired and revoked, for the own account (#596); never another person's.</summary>
    /// <param name="person">The identifier of the person.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public Task<IReadOnlyList<PersonGrant>> OfPersonAsync(long person, CancellationToken cancellationToken) => DomainGrantReads.OfPersonAsync(dataSource, person, cancellationToken);

    private Task<DomainGrantOutcome> GrantAsync(DomainGrantTarget target, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target.Terms);
        return target.Terms.Hold
            ? WriteCheckedAsync(DomainGrantStatements.Grant, target, DomainGrantOutcome.Granted, cancellationToken)
            : Task.FromResult(DomainGrantOutcome.TermsInvalid);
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

    /// <summary>The grant of the person valid in the domain now and the reference of its term, read in the transaction of the reading it allows; null without one.</summary>
    /// <param name="commandOf">Makes a command in the transaction of the reading.</param>
    /// <param name="personId">Who reads.</param>
    /// <param name="domainId">The domain read.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    internal static async Task<GrantInForce?> InForceWithTermAsync(Func<string, NpgsqlCommand> commandOf, long personId, int domainId, CancellationToken cancellationToken)
    {
        var command = commandOf(DomainGrantStatements.InForce);
        await using (command.ConfigureAwait(false))
        {
            PersonQueries.Add(command, "person", NpgsqlDbType.Bigint, personId);
            PersonQueries.Add(command, "domain", NpgsqlDbType.Integer, domainId);
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    return null;
                }

                var term = await reader.IsDBNullAsync(1, cancellationToken).ConfigureAwait(false) ? null : reader.GetString(1);
                return new GrantInForce(reader.GetInt64(0), term);
            }
        }
    }

    private Task<DomainGrantOutcome> WriteCheckedAsync(string statement, DomainGrantTarget target, DomainGrantOutcome done, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target.Person);
        ArgumentNullException.ThrowIfNull(target.Domain);
        return WriteAsync(statement, target, done, cancellationToken);
    }

    private async Task<DomainGrantOutcome> WriteAsync(string statement, DomainGrantTarget target, DomainGrantOutcome done, CancellationToken cancellationToken)
    {
        var attempt = await ConflictRetry.RunAsync(
            () => OnceAsync(statement, target, done, cancellationToken), made => made.Chain == CustodyOutcome.Conflict, Retries, cancellationToken).ConfigureAwait(false);
        return attempt.Outcome;
    }

    /// <summary>One transaction: the grant or the revocation, its event, and the assignments it gives or takes; the refusal of any leaves nothing written.</summary>
    private async Task<Attempt> OnceAsync(string statement, DomainGrantTarget target, DomainGrantOutcome done, CancellationToken cancellationToken)
    {
        var refusal = done;
        var chain = await CustodyTransaction.RunAsync(
            dataSource,
            async scope =>
            {
                var (outcome, grantId) = await DomainGrantRows.RowAsync(scope, statement, target, done, cancellationToken).ConfigureAwait(false);
                refusal = outcome;
                return grantId is { } id ? await RecordAsync(scope, id, target, cancellationToken).ConfigureAwait(false) : null;
            },
            cancellationToken).ConfigureAwait(false);
        if (chain is null)
        {
            return new Attempt(refusal, Chain: null);
        }

        return new Attempt(chain.Outcome == CustodyOutcome.Appended ? done : DomainGrantOutcome.ChainRefused, chain.Outcome);
    }

    private static async Task<CustodyResult> RecordAsync(CustodyScope scope, long grantId, DomainGrantTarget target, CancellationToken cancellationToken)
    {
        var appended = await CustodyAppend.AppendAsync(scope, EventOf(grantId, target), cancellationToken).ConfigureAwait(false);
        if (appended.Outcome == CustodyOutcome.Appended && await AssignmentRule.OnGrantAsync(scope, grantId, cancellationToken).ConfigureAwait(false) is { Outcome: not CustodyOutcome.Appended } refused)
        {
            return refused;
        }

        return await CustodyAppend.CommitIfAppendedAsync(scope, appended, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The renewal in one transaction: the revocation and the new grant in one statement, then the event of each; a refusal of the first event leaves the second unwritten, and nothing is kept.
    /// </summary>
    private async Task<Attempt> RenewOnceAsync(DomainGrantTarget target, CancellationToken cancellationToken)
    {
        var refusal = DomainGrantOutcome.Renewed;
        var chain = await CustodyTransaction.RunAsync(
            dataSource,
            async scope =>
            {
                var (outcome, row) = await DomainGrantRows.RenewRowAsync(scope, target, cancellationToken).ConfigureAwait(false);
                refusal = outcome;
                if (row is not { } renewed)
                {
                    return null;
                }

                var author = AuthorOf(target);
                var revoked = await CustodyAppend.AppendAsync(scope, CustodyEvent.DomainGrantRevoked(author, renewed.Old), cancellationToken).ConfigureAwait(false);
                return revoked.Outcome != CustodyOutcome.Appended
                    ? revoked
                    : await CustodyAppend.CommitIfAppendedAsync(
                        scope, await CustodyAppend.AppendAsync(scope, CustodyEvent.DomainGranted(author, renewed.New, renewed.Term), cancellationToken).ConfigureAwait(false), cancellationToken)
                        .ConfigureAwait(false);
            },
            cancellationToken).ConfigureAwait(false);
        if (chain is null)
        {
            return new Attempt(refusal, Chain: null);
        }

        return new Attempt(chain.Outcome == CustodyOutcome.Appended ? DomainGrantOutcome.Renewed : DomainGrantOutcome.ChainRefused, chain.Outcome);
    }

    private static CustodyAuthor AuthorOf(DomainGrantTarget target) => target.By is { } by ? CustodyAuthor.Person(by) : CustodyAuthor.System;

    private static CustodyEvent EventOf(long grantId, DomainGrantTarget target) =>
        target.Terms is { } terms ? CustodyEvent.DomainGranted(AuthorOf(target), grantId, terms.TermReference) : CustodyEvent.DomainGrantRevoked(AuthorOf(target), grantId);

    /// <summary>How one attempt ended, and what the chain answered when the change reached it.</summary>
    private sealed record Attempt(DomainGrantOutcome Outcome, CustodyOutcome? Chain);
}
