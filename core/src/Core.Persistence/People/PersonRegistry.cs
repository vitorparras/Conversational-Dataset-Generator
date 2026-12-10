using System.Data.Common;
using Core.Persistence.Custody;
using Npgsql;
using NpgsqlTypes;

namespace Core.Persistence.People;

/// <summary>
/// The people who operate the system. Each operation writes the person, the record of what was done and the event of the chain of custody in one transaction, so that
/// the history never lacks a change nor holds one that did not happen. A person is deactivated and never deleted; what they reach comes from grants.
/// </summary>
public sealed class PersonRegistry
{
    private const string NamesOfIds = "SELECT id, name FROM public.person WHERE id = ANY(@ids)";
    private const string NameOfId = "SELECT name FROM public.person WHERE id = @id";

    private readonly NpgsqlDataSource dataSource;

    /// <summary>The registry writes through the data source built with the application's credential.</summary>
    public PersonRegistry(NpgsqlDataSource dataSource)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        this.dataSource = dataSource;
    }

    /// <summary>Adds a person, active, with the function given; a refusal writes nothing.</summary>
    /// <param name="person">The name of use and the function.</param>
    /// <param name="author">Who acts: a person of the registry, or the system declared as such; never left out.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public Task<PersonResult> CreateAsync(NewPerson person, CustodyAuthor author, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(person);
        ArgumentNullException.ThrowIfNull(author);
        return AddAsync(person, author, cancellationToken);
    }

    private async Task<PersonResult> AddAsync(NewPerson person, CustodyAuthor author, CancellationToken cancellationToken)
    {
        if (PersonRefusals.Judge(person) is { } refusal)
        {
            return refusal;
        }

        try
        {
            var statement = new PersonStatement(
                PersonStatements.Create,
                command =>
                {
                    Add(command, "name", NpgsqlDbType.Text, person.Name);
                    Add(command, "function", NpgsqlDbType.Text, person.Function);
                    Add(command, "actor", NpgsqlDbType.Bigint, author.PersonId);
                },
                CustodyStep.PersonCreated);
            return await dataSource.WriteChainedAsync(statement, author, cancellationToken).ConfigureAwait(false)
                ?? await dataSource.ActorRefusalAsync(author.PersonId, cancellationToken).ConfigureAwait(false)
                ?? PersonRefusals.ActorDeactivated();
        }
        catch (PostgresException refused) when (refused.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            return PersonRefusals.NameTaken();
        }
    }

    /// <summary>Deactivates a person; the person stays in the registry and in the history.</summary>
    /// <param name="personId">The person to deactivate.</param>
    /// <param name="author">Who acts: a person of the registry, or the system declared as such; never left out.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public Task<PersonResult> DeactivateAsync(long personId, CustodyAuthor author, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(author);
        return RemoveAsync(personId, author, cancellationToken);
    }

    private async Task<PersonResult> RemoveAsync(long personId, CustodyAuthor author, CancellationToken cancellationToken)
    {
        var statement = new PersonStatement(
            PersonStatements.Deactivate,
            command =>
            {
                Add(command, "id", NpgsqlDbType.Bigint, personId);
                Add(command, "actor", NpgsqlDbType.Bigint, author.PersonId);
            },
            CustodyStep.PersonDeactivated,
            personId);
        return await dataSource.WriteChainedAsync(statement, author, cancellationToken).ConfigureAwait(false)
            ?? await WhyNotDeactivatedAsync(personId, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Deactivates a person as <see cref="DeactivateAsync" /> does, except the last active holder of the administration function, who is refused with their own outcome: the check and the write are
    /// one statement in the serializable transaction of the chain, so that two deactivations at once cannot leave the installation with none.
    /// </summary>
    /// <param name="personId">The person to deactivate.</param>
    /// <param name="author">Who acts: a person of the registry, or the system declared as such; never left out.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public Task<PersonResult> DeactivateKeepingAdministrationAsync(long personId, CustodyAuthor author, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(author);
        return RemoveKeepingAsync(personId, author, cancellationToken);
    }

    private async Task<PersonResult> RemoveKeepingAsync(long personId, CustodyAuthor author, CancellationToken cancellationToken)
    {
        var statement = new PersonStatement(
            PersonStatements.DeactivateKeepingAdministration,
            command =>
            {
                Add(command, "id", NpgsqlDbType.Bigint, personId);
                PersonQueries.AddActor(command, author.PersonId);
                Add(command, "administration", NpgsqlDbType.Text, PersonFunctions.Administration);
            },
            CustodyStep.PersonDeactivated,
            personId);
        return await dataSource.WriteChainedAsync(statement, author, cancellationToken).ConfigureAwait(false)
            ?? await WhyNotKeptAsync(personId, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The function of an active person; null when nobody has the identifier or the person is deactivated. It does not authenticate.</summary>
    /// <param name="personId">The person whose function is asked.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<string?> ActiveFunctionOfAsync(long personId, CancellationToken cancellationToken)
    {
        var command = dataSource.CreateCommand(PersonStatements.ActiveFunctionOf);
        await using (command.ConfigureAwait(false))
        {
            Add(command, "id", NpgsqlDbType.Bigint, personId);
            return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as string;
        }
    }

    /// <summary>Gives an active person another function, keeping the previous one in the history; a function outside the policy writes nothing.</summary>
    /// <param name="personId">The person whose function changes.</param>
    /// <param name="function">One of <see cref="PersonFunctions.Accepted" />.</param>
    /// <param name="author">Who acts: a person of the registry, or the system declared as such; never left out.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public Task<PersonResult> ChangeFunctionAsync(long personId, string function, CustodyAuthor author, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(function);
        ArgumentNullException.ThrowIfNull(author);
        return ReplaceFunctionAsync(personId, function, author, cancellationToken);
    }

    private async Task<PersonResult> ReplaceFunctionAsync(long personId, string function, CustodyAuthor author, CancellationToken cancellationToken)
    {
        if (PersonRefusals.NotAccepted(function) is { } refusal)
        {
            return refusal;
        }

        var statement = new PersonStatement(
            PersonStatements.ChangeFunction,
            command =>
            {
                Add(command, "id", NpgsqlDbType.Bigint, personId);
                Add(command, "function", NpgsqlDbType.Text, function);
                Add(command, "actor", NpgsqlDbType.Bigint, author.PersonId);
            },
            CustodyStep.PersonFunctionChanged,
            personId);
        return await dataSource.WriteChainedAsync(statement, author, cancellationToken).ConfigureAwait(false)
            ?? await WhyNotChangedAsync(personId, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Whether a person may enter: registered and active. It does not authenticate; it only answers for the state of the person.</summary>
    /// <param name="personId">The person who asks to enter.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<EntryStatus> AdmitAsync(long personId, CancellationToken cancellationToken) =>
        await dataSource.ReadActiveAsync(personId, cancellationToken).ConfigureAwait(false) switch
        {
            true => EntryStatus.Admitted,
            false => EntryStatus.Deactivated,
            null => EntryStatus.Unknown,
        };

    /// <summary>The identifier of the person who goes by the name of use, active or not; null when nobody does. It does not authenticate.</summary>
    /// <param name="name">The name of use the person gave to enter.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public Task<long?> IdOfAsync(string name, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(name);
        return FindAsync(name, cancellationToken);
    }

    private async Task<long?> FindAsync(string name, CancellationToken cancellationToken)
    {
        var command = dataSource.CreateCommand(PersonStatements.IdOfName);
        await using (command.ConfigureAwait(false))
        {
            Add(command, "name", NpgsqlDbType.Text, name);
            return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as long?;
        }
    }

    /// <summary>What a person reaches. Concessions are not recorded yet, so everyone reaches nothing, and an empty reach is no error.</summary>
    /// <param name="personId">The person whose reach is asked.</param>
    public static PersonReach ReachOf(long personId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(personId);
        return PersonReach.None;
    }

    private static void Add(NpgsqlCommand command, string name, NpgsqlDbType type, object? value) =>
        PersonQueries.Add(command, name, type, value);

    private async Task<PersonResult> WhyNotDeactivatedAsync(long personId, CancellationToken cancellationToken) =>
        await dataSource.ReadActiveAsync(personId, cancellationToken).ConfigureAwait(false) is null ? PersonRefusals.NotFound() : PersonRefusals.Deactivated();

    private async Task<PersonResult> WhyNotKeptAsync(long personId, CancellationToken cancellationToken) =>
        await dataSource.ReadActiveAsync(personId, cancellationToken).ConfigureAwait(false) switch
        {
            null => PersonRefusals.NotFound(),
            false => PersonRefusals.Deactivated(),
            true => PersonRefusals.LastAdministrator(),
        };

    private async Task<PersonResult> WhyNotChangedAsync(long personId, CancellationToken cancellationToken) =>
        await dataSource.ReadActiveAsync(personId, cancellationToken).ConfigureAwait(false) switch
        {
            null => PersonRefusals.NotFound(),
            false => PersonRefusals.Deactivated(),
            true => PersonRefusals.FunctionUnchanged(),
        };

    /// <summary>Whether the registry has nobody at all, active or not, which is the one state where the first person can be made. It does not authenticate.</summary>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<bool> IsEmptyAsync(CancellationToken cancellationToken)
    {
        var command = dataSource.CreateCommand(PersonStatements.NobodyRegistered);
        await using (command.ConfigureAwait(false))
        {
            return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is true;
        }
    }

    private const string Narrowing = """
        WHERE (@name::text IS NULL OR position(lower(@name::text) in lower(name)) > 0)
          AND (@function::text IS NULL OR function_name = @function::text)
          AND (@active::boolean IS NULL OR active = @active::boolean)
        """;

    // One statement, so the total and the page are read from the same snapshot; the page is clamped there, and with nobody left the one row it answers has no person.
    private const string PageMatching = """
        WITH matching AS (
            SELECT id, name, function_name, active, count(*) OVER () AS counted, row_number() OVER (ORDER BY lower(name), id) AS place
            FROM public.person
        """ + " " + Narrowing + """
        ),
        shown AS (
            SELECT coalesce(max(counted), 0)::integer AS total,
                   LEAST(GREATEST(@page, 1), GREATEST(1, (coalesce(max(counted), 0)::integer + @size - 1) / @size)) AS page
            FROM matching
        )
        SELECT shown.total, shown.page, matching.id, matching.name, matching.function_name, matching.active
        FROM shown LEFT JOIN matching ON matching.place > (shown.page - 1) * @size AND matching.place <= shown.page * @size
        ORDER BY matching.place
        """;

    /// <summary>
    /// One page of the people the filter leaves, by name, with how many it leaves; the page asked beyond the last is the last, and one below the first is the first.
    /// It reads only the name, the function and the state, which are what the list shows.
    /// </summary>
    /// <param name="filter">What narrows the list.</param>
    /// <param name="page">The page, counted from one.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public Task<PersonPage> ListAsync(PersonFilter filter, int page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        return PageAsync(filter, page, cancellationToken);
    }

    private async Task<PersonPage> PageAsync(PersonFilter filter, int page, CancellationToken cancellationToken)
    {
        var command = dataSource.CreateCommand(PageMatching);
        await using (command.ConfigureAwait(false))
        {
            Bind(command, filter);
            _ = command.Parameters.AddWithValue("size", NpgsqlDbType.Integer, PersonPage.Size);
            _ = command.Parameters.AddWithValue("page", NpgsqlDbType.Integer, page);
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                return await PageOfAsync(reader, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private static void Bind(NpgsqlCommand command, PersonFilter filter)
    {
        _ = command.Parameters.AddWithValue("name", NpgsqlDbType.Text, string.IsNullOrWhiteSpace(filter.Name) ? DBNull.Value : filter.Name.Trim());
        _ = command.Parameters.AddWithValue("function", NpgsqlDbType.Text, (object?)filter.Function ?? DBNull.Value);
        _ = command.Parameters.AddWithValue("active", NpgsqlDbType.Boolean, filter.Active.HasValue ? filter.Active.Value : DBNull.Value);
    }

    private static async Task<PersonPage> PageOfAsync(DbDataReader reader, CancellationToken cancellationToken)
    {
        var people = new List<ListedPerson>();
        var (total, shown) = (0, 1);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            (total, shown) = ((int)reader["total"], (int)reader["page"]);
            if (reader["id"] is long id)
            {
                people.Add(new ListedPerson(id, (string)reader["name"], (string)reader["function_name"], (bool)reader["active"]));
            }
        }

        return new PersonPage(people, total, shown);
    }

    /// <summary>
    /// The names of use of the people with the identifiers given, active or not, read in one query, so that a list says who did something without one reading for each line.
    /// An identifier nobody has is left out, and the one who shows the list says so. It does not authenticate.
    /// </summary>
    /// <param name="ids">The identifiers, which may repeat.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public Task<IReadOnlyDictionary<long, string>> NamesOfAsync(IEnumerable<long> ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var distinct = new HashSet<long>(ids);
        var given = new long[distinct.Count];
        distinct.CopyTo(given);
        return NamingAsync(given, cancellationToken);
    }

    private async Task<IReadOnlyDictionary<long, string>> NamingAsync(long[] ids, CancellationToken cancellationToken)
    {
        if (ids.Length == 0)
        {
            return new Dictionary<long, string>();
        }

        var command = dataSource.CreateCommand(NamesOfIds);
        await using (command.ConfigureAwait(false))
        {
            _ = command.Parameters.Add(new NpgsqlParameter<long[]>("ids", ids));
            return await ReadNamesAsync(command, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task<Dictionary<long, string>> ReadNamesAsync(NpgsqlCommand command, CancellationToken cancellationToken)
    {
        var names = new Dictionary<long, string>();
        var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        await using (reader.ConfigureAwait(false))
        {
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                names[reader.GetInt64(0)] = reader.GetString(1);
            }
        }

        return names;
    }

    /// <summary>The name of use of the person, active or not; null when nobody has the identifier. It does not authenticate.</summary>
    /// <param name="personId">The identifier the registry gave.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<string?> NameOfAsync(long personId, CancellationToken cancellationToken)
    {
        var command = dataSource.CreateCommand(NameOfId);
        await using (command.ConfigureAwait(false))
        {
            Add(command, "id", NpgsqlDbType.Bigint, personId);
            return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as string;
        }
    }
}
