using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Custody.Chain.Append;
using Npgsql;
using NpgsqlTypes;

namespace Core.Persistence.People;

/// <summary>
/// The passwords of the people. A password is kept as what its derivation left, with a salt of each person, and is checked in constant time. When a person enters with the right password
/// and the work factor stored is lower than the current one, the derivation is made again with the current factor. No password, salt or result reaches a log or an exception.
/// </summary>
public sealed class PersonCredentials
{
    private const int AlgorithmColumn = 0;
    private const int FactorColumn = 1;
    private const int SaltColumn = 2;
    private const int DerivedColumn = 3;

    private readonly NpgsqlDataSource dataSource;
    private readonly PasswordDerivation derivation;

    /// <summary>The store writes through the data source built with the application's credential and derives with the work factor of the derivation given.</summary>
    public PersonCredentials(NpgsqlDataSource dataSource, PasswordDerivation derivation)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentNullException.ThrowIfNull(derivation);
        this.dataSource = dataSource;
        this.derivation = derivation;
    }

    /// <summary>Sets the password of an active person, replacing the one they had, and records the act without any value of it; a refusal writes nothing.</summary>
    /// <param name="personId">The person whose password is set.</param>
    /// <param name="password">The password; it must follow <see cref="PasswordRule"/>.</param>
    /// <param name="author">Who acts: a person of the registry, or the system declared as such; never left out.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public Task<PersonResult> SetPasswordAsync(long personId, string password, CustodyAuthor author, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(password);
        ArgumentNullException.ThrowIfNull(author);
        return ReplaceAsync(personId, new Replacement(password, author, Recorded: null), cancellationToken);
    }

    /// <summary>Sets the password as <see cref="SetPasswordAsync"/> does and tells the person in the same transaction, so that a notice that cannot be written leaves the password as it was.</summary>
    /// <param name="personId">The person whose password is set.</param>
    /// <param name="password">The password; it must follow <see cref="PasswordRule"/>.</param>
    /// <param name="reset">Who acts and how many sessions the act ends.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public Task<PersonResult> ResetPasswordAsync(long personId, string password, PasswordReset reset, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(password);
        ArgumentNullException.ThrowIfNull(reset);
        ArgumentOutOfRangeException.ThrowIfNegative(reset.SessionsEnded);
        return ReplaceAsync(personId, new Replacement(password, reset.Author, Recorded: null, reset.SessionsEnded), cancellationToken);
    }

    /// <summary>
    /// Changes the password of an active person who gave the one they had, which the caller has checked, and records the act as theirs, with how many of their other
    /// sessions it ends and no value of any password; a refusal writes nothing.
    /// </summary>
    /// <param name="personId">The person who changes their own password.</param>
    /// <param name="password">The new password; it must follow <see cref="PasswordRule"/>.</param>
    /// <param name="sessionsEnded">How many of their other sessions the change ends, for the record.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public Task<PersonResult> ChangeOwnPasswordAsync(long personId, string password, int sessionsEnded, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(password);
        var recorded = CustodyEvent.PasswordChanged(personId, sessionsEnded);
        return ReplaceAsync(personId, new Replacement(password, CustodyAuthor.Person(personId), recorded), cancellationToken);
    }

    /// <summary>Whether the password is the one of an active person; when it is and the work factor stored is lower than the current, the derivation is made again with the current one.</summary>
    /// <param name="personId">The person who asks to enter.</param>
    /// <param name="password">The password offered.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public Task<PasswordOutcome> VerifyAsync(long personId, string password, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(password);
        return CheckAsync(personId, password, cancellationToken);
    }

    /// <summary>Whether the password in force was set by another person, which the person must change before anything else; none is expired for a person without a password.</summary>
    /// <param name="personId">The person who entered.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public async Task<bool> PasswordExpiredAsync(long personId, CancellationToken cancellationToken)
    {
        var command = dataSource.CreateCommand(CredentialStatements.Expired);
        await using (command.ConfigureAwait(false))
        {
            PersonQueries.Add(command, "id", NpgsqlDbType.Bigint, personId);
            return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is true;
        }
    }

    private static PasswordOutcome Judge(bool? active, Credential? stored, bool matches) => (active, stored, matches) switch
    {
        (null, _, _) => PasswordOutcome.Unknown,
        (false, _, _) => PasswordOutcome.Deactivated,
        (_, null, _) => PasswordOutcome.NoPassword,
        (_, _, false) => PasswordOutcome.Wrong,
        _ => PasswordOutcome.Accepted,
    };

    private static async Task<Credential?> ReadAsync(NpgsqlDataSource source, long personId, CancellationToken cancellationToken)
    {
        var command = source.CreateCommand(CredentialStatements.Read);
        await using (command.ConfigureAwait(false))
        {
            PersonQueries.Add(command, "id", NpgsqlDbType.Bigint, personId);
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                return await CredentialOfAsync(reader, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private static async Task<Credential?> CredentialOfAsync(NpgsqlDataReader reader, CancellationToken cancellationToken)
    {
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        var salt = await reader.GetFieldValueAsync<byte[]>(SaltColumn, cancellationToken).ConfigureAwait(false);
        var derived = await reader.GetFieldValueAsync<byte[]>(DerivedColumn, cancellationToken).ConfigureAwait(false);
        return new Credential(reader.GetString(AlgorithmColumn), reader.GetInt32(FactorColumn), salt, derived);
    }

    /// <summary>A refusal of the server may carry the row that failed, which here is the salt and the result; only the code of the refusal leaves.</summary>
    private static async Task<T> WithoutRowAsync<T>(Func<Task<T>> write)
    {
        try
        {
            return await write().ConfigureAwait(false);
        }
        catch (PostgresException refused)
        {
            throw new InvalidOperationException($"The server refused to write the credential (SQLSTATE {refused.SqlState}).");
        }
    }

    private static void Bind(NpgsqlCommand command, long personId, Credential credential)
    {
        PersonQueries.Add(command, "id", NpgsqlDbType.Bigint, personId);
        PersonQueries.Add(command, "algorithm", NpgsqlDbType.Text, credential.Algorithm);
        PersonQueries.Add(command, "factor", NpgsqlDbType.Integer, credential.WorkFactor);
        PersonQueries.Add(command, "salt", NpgsqlDbType.Bytea, credential.Salt);
        PersonQueries.Add(command, "derived", NpgsqlDbType.Bytea, credential.Derived);
    }

    private async Task<PersonResult> ReplaceAsync(long personId, Replacement replacement, CancellationToken cancellationToken)
    {
        if (PasswordRule.Judge(replacement.Password) is { } weak)
        {
            return weak;
        }

        var credential = derivation.Derive(replacement.Password);
        var statement = new PersonStatement(
            CredentialStatements.Set,
            command =>
            {
                Bind(command, personId, credential);
                PersonQueries.Add(command, "actor", NpgsqlDbType.Bigint, replacement.Author.PersonId);
                PersonQueries.Add(command, "sessions", NpgsqlDbType.Integer, replacement.SessionsTold);
            },
            replacement.Recorded?.Step ?? CustodyStep.PersonPasswordSet,
            personId,
            replacement.Recorded);
        return await WithoutRowAsync(() => dataSource.WriteChainedAsync(statement, replacement.Author, cancellationToken)).ConfigureAwait(false)
            ?? await WhyNotSetAsync(personId, cancellationToken).ConfigureAwait(false);
    }

    private async Task<PersonResult> WhyNotSetAsync(long personId, CancellationToken cancellationToken) =>
        await dataSource.ReadActiveAsync(personId, cancellationToken).ConfigureAwait(false) is null ? PersonRefusals.NotFound() : PersonRefusals.Deactivated();

    private sealed record Replacement(string Password, CustodyAuthor Author, CustodyEvent? Recorded, int? SessionsTold = null);

    private async Task<PasswordOutcome> CheckAsync(long personId, string password, CancellationToken cancellationToken)
    {
        var active = await dataSource.ReadActiveAsync(personId, cancellationToken).ConfigureAwait(false);
        var stored = active is true ? await ReadAsync(dataSource, personId, cancellationToken).ConfigureAwait(false) : null;
        var outcome = Judge(active, stored, derivation.Matches(stored, password));
        if (outcome == PasswordOutcome.Accepted && derivation.IsBehind(stored!))
        {
            await RecomputeAsync(personId, stored!, password, cancellationToken).ConfigureAwait(false);
        }

        return outcome;
    }

    private async Task RecomputeAsync(long personId, Credential previous, string password, CancellationToken cancellationToken)
    {
        var current = derivation.Derive(password);
        var statement = new PersonStatement(
            CredentialStatements.Recompute,
            command =>
            {
                Bind(command, personId, current);
                PersonQueries.Add(command, "previous", NpgsqlDbType.Bytea, previous.Derived);
            },
            CustodyStep.CredentialRecomputed,
            personId);
        _ = await WithoutRowAsync(() => dataSource.WriteChainedAsync(statement, CustodyAuthor.Person(personId), cancellationToken)).ConfigureAwait(false);
    }

    /// <summary>
    /// Adds the first person of the installation, already with a password, by the system and only if the registry has nobody. The person, the password and the two events of the chain are
    /// one transaction: a person with no password would close this way in and leave nobody able to enter.
    /// </summary>
    /// <param name="person">The name of use and the function.</param>
    /// <param name="password">The password; it must follow <see cref="PasswordRule"/>.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public Task<PersonResult> CreateFirstAsync(NewPerson person, string password, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(person);
        ArgumentNullException.ThrowIfNull(password);
        return AddFirstAsync(person, password, cancellationToken);
    }

    private async Task<PersonResult> AddFirstAsync(NewPerson person, string password, CancellationToken cancellationToken)
    {
        if (PersonRefusals.Judge(person) is { } refusal)
        {
            return refusal;
        }

        if (PasswordRule.Judge(password) is { } weak)
        {
            return weak;
        }

        var credential = derivation.Derive(password);
        return await WithoutRowAsync(() => WriteFirstAsync(person, credential, cancellationToken)).ConfigureAwait(false);
    }

    private async Task<PersonResult> WriteFirstAsync(NewPerson person, Credential credential, CancellationToken cancellationToken)
    {
        long created = 0;
        try
        {
            var result = await CustodyTransaction.RunAsync(
                dataSource,
                async scope =>
                {
                    created = await MakeAsync(scope, person, cancellationToken).ConfigureAwait(false) ?? 0;
                    return created == 0 ? null : await GivePasswordAsync(scope, created, credential, cancellationToken).ConfigureAwait(false);
                },
                cancellationToken).ConfigureAwait(false);
            return result is null ? PersonRefusals.RegistryNotEmpty() : PersonRefusals.Chained(result, created);
        }
        catch (PostgresException refused) when (refused.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            // Two at once with the same name: the one that lost met the person the other had just made.
            return PersonRefusals.RegistryNotEmpty();
        }
    }

    private static Task<long?> MakeAsync(CustodyScope scope, NewPerson person, CancellationToken cancellationToken)
    {
        var statement = new PersonStatement(
            PersonStatements.CreateFirst,
            command =>
            {
                PersonQueries.Add(command, "name", NpgsqlDbType.Text, person.Name);
                PersonQueries.Add(command, "function", NpgsqlDbType.Text, person.Function);
            },
            CustodyStep.PersonCreated);
        return PersonQueries.ScalarAsync(scope, statement, cancellationToken);
    }

    /// <summary>The rest of the transaction that made the person: the event of it, the password and its event; committed only when all of it was written.</summary>
    private static async Task<CustodyResult> GivePasswordAsync(CustodyScope scope, long personId, Credential credential, CancellationToken cancellationToken)
    {
        var made = await CustodyAppend.AppendAsync(scope, BySystem(personId, CustodyStep.PersonCreated), cancellationToken).ConfigureAwait(false);
        if (made.Outcome != CustodyOutcome.Appended)
        {
            return made;
        }

        var password = new PersonStatement(
            CredentialStatements.Set,
            command =>
            {
                Bind(command, personId, credential);
                PersonQueries.AddActor(command, actor: null);
                PersonQueries.Add(command, "sessions", NpgsqlDbType.Integer, value: null);
            },
            CustodyStep.PersonPasswordSet);
        _ = await PersonQueries.ScalarAsync(scope, password, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("The password of the first person was not written.");
        var set = await CustodyAppend.AppendAsync(scope, BySystem(personId, CustodyStep.PersonPasswordSet), cancellationToken).ConfigureAwait(false);
        return await CustodyAppend.CommitIfAppendedAsync(scope, set, cancellationToken).ConfigureAwait(false);
    }

    private static CustodyEvent BySystem(long personId, CustodyStep step) =>
        CustodyEvent.Of(CustodyAuthor.System, new CustodyItem(CustodyItemKind.Person, personId), step, CustodyReason.AdministrativeAct);
}
