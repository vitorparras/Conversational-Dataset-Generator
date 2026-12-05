using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Custody.Chain.Append;
using Npgsql;
using NpgsqlTypes;

namespace Core.Persistence.People;

public sealed partial class PersonCredentials
{
    /// <summary>
    /// Adds the first person of the installation, of the technical administration and already with a password, by the system and only if the registry has nobody. The person, the password and
    /// the two events of the chain are one transaction: a person with no password would close this way in and leave nobody able to enter.
    /// </summary>
    /// <param name="name">The name of use.</param>
    /// <param name="password">The password; it must not be empty.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public Task<PersonResult> CreateFirstAsync(string name, string password, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(password);
        return AddFirstAsync(new NewPerson(name, PersonFunctions.Administration), password, cancellationToken);
    }

    private async Task<PersonResult> AddFirstAsync(NewPerson person, string password, CancellationToken cancellationToken)
    {
        if (PersonRefusals.Judge(person) is { } refusal)
        {
            return refusal;
        }

        if (password.Length == 0)
        {
            return PersonRefusals.PasswordInvalid();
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
