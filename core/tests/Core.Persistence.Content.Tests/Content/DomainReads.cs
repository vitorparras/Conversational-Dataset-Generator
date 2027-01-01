using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json.Nodes;
using Core.Persistence.Content;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// Every reading of content the system exposes, the ones of <see cref="ContentQueries.All"/> and the ones the database answers by a function, asked over the two populated domains. A reading is asked as each actor and with the keys of each turn until one brings
/// something of its domain; a parameter with no value here stops the test, so that a reading that comes in is given one.
/// </summary>
[SuppressMessage("Major Bug", "S3453", Justification = "CreateAsync instantiates it; the constructor is private because the creation waits for the database.")]
internal sealed partial class DomainReads : IAsyncDisposable
{
    private const string SampleText = nameof(ContentQueries.ReadSampleText);

    private static readonly string[] Actors = ["system:guarantee_check", "system:draft_discard", "person:1", "person:3", "person:4"];

    private readonly ScratchDatabase database;
    private readonly string at;
    private readonly IReadOnlyDictionary<string, string> statements;

    private DomainReads(ScratchDatabase database, string at, IReadOnlyDictionary<string, string> statements) => (this.database, this.at, this.statements) = (database, at, statements);

    /// <summary>The name of every reading, in order.</summary>
    public IReadOnlyList<string> Names => [.. statements.Keys.Order(StringComparer.Ordinal)];

    [SuppressMessage("Reliability", "CA2000", Justification = "The readings take the database and let go of it with themselves.")]
    public static async Task<DomainReads> CreateAsync()
    {
        var database = await ScratchDatabase.MigratedAsync();
        var at = await PopulatedDomain.SeedAsync(database);
        await using var connection = await Sql.OpenAsync(database.AppConnectionString);
        var queries = ContentQueries.All.Where(query => query.Key.StartsWith("Read", StringComparison.Ordinal));
        return new DomainReads(database, at, queries.Concat(await FunctionsAsync(connection)).ToDictionary(StringComparer.Ordinal));
    }

    /// <summary>How each reading is asked to bring something of the domain that the domain with no content does not answer alike; a reading that never does is not among them.</summary>
    public async Task<IReadOnlyDictionary<string, Asking>> AskingsAsync(int domain)
    {
        await using var connection = await Sql.OpenAsync(database.AppConnectionString);
        var found = new Dictionary<string, Asking>(StringComparer.Ordinal);
        foreach (var name in Names)
        {
            foreach (var asking in Enumerable.Range(1, PopulatedDomain.Turns).SelectMany(turn => Actors.Select(actor => new Asking(actor, domain, turn))))
            {
                var own = await AnswerAsync(connection, domain, name, asking);
                if (Brings(own) && !own.SequenceEqual(await AnswerAsync(connection, PopulatedDomain.Empty, name, asking), StringComparer.Ordinal))
                {
                    found.Add(name, asking);
                    break;
                }
            }
        }

        return found;
    }

    /// <summary>What each reading answers with the domain declared, none for null, asked as every actor for the keys of each of the two domains, as the application and as the owner of the tables; the rows in one order, since not every reading gives them one.</summary>
    public async Task<IReadOnlyDictionary<string, string>> AnswersAsync(int? declared, IReadOnlyList<IReadOnlyDictionary<string, Asking>> askings)
    {
        var answers = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var role in new[] { database.AppConnectionString, database.OwnerConnectionString })
        {
            await using var connection = await Sql.OpenAsync(role);
            foreach (var actor in Actors)
            {
                // A text of the sample comes last: the event it asks for would stand before the readings that follow it.
                var asked = askings.SelectMany(each => each).Select(found => (Name: found.Key, Asking: found.Value with { Actor = actor })).OrderBy(each => each.Name == SampleText).ToList();
                foreach (var ((name, asking), rows) in asked.Zip(await AnswerAllAsync(connection, declared, actor, asked)))
                {
                    answers.Add($"{connection.UserName} {name} {asking.Domain} {actor}", string.Join('\n', rows.Order(StringComparer.Ordinal)));
                }
            }
        }

        return answers;
    }

    /// <summary>Takes away everything the domain holds.</summary>
    public Task RemoveAsync(int domain) => PopulatedDomain.RemoveAsync(database, domain);

    public ValueTask DisposeAsync() => database.DisposeAsync();

    private static bool Brings(IReadOnlyList<string> rows) => rows.Count > 0 && JsonNode.Parse(rows[0])!.AsObject().Any(column => column.Value is not null);

    private async Task<IReadOnlyList<string>> AnswerAsync(NpgsqlConnection connection, int? declared, string name, Asking asking) =>
        Assert.Single(await AnswerAllAsync(connection, declared, asking.Actor, [(name, asking)]));

    /// <summary>The rows of each reading, as the database writes them, in one transaction that declares the actor and the domain as the host does and is taken back; all in one trip to the server.</summary>
    private async Task<IReadOnlyList<IReadOnlyList<string>>> AnswerAllAsync(NpgsqlConnection connection, int? declared, string actor, IReadOnlyList<(string Name, Asking Asking)> asked)
    {
        var token = TestContext.Current.CancellationToken;
        await using var transaction = await connection.BeginTransactionAsync(token);
        await using var batch = new NpgsqlBatch(connection, transaction);
        batch.BatchCommands.Add(Declaring(declared, actor));
        foreach (var (name, asking) in asked)
        {
            var values = ValuesOf(asking);
            if (name == SampleText)
            {
                batch.BatchCommands.Add(Recording(values["item"]!));
            }

            batch.BatchCommands.Add(Reading(name, values));
        }

        await using var reader = await batch.ExecuteReaderAsync(token);
        var answers = new List<IReadOnlyList<string>>();
        while (await reader.NextResultAsync(token))
        {
            var rows = new List<string>();
            while (await reader.ReadAsync(token))
            {
                rows.Add(reader.GetString(0));
            }

            answers.Add(rows);
        }

        Assert.Equal(asked.Count, answers.Count);
        return answers;
    }

    private static NpgsqlBatchCommand Declaring(int? declared, string actor)
    {
        var declaring = new NpgsqlBatchCommand("SELECT set_config('app.domain', @domain, true), set_config('app.actor', @actor, true), set_config('app.content_scope', @scope, true)");
        _ = declaring.Parameters.AddWithValue("domain", declared?.ToString(CultureInfo.InvariantCulture) ?? string.Empty);
        _ = declaring.Parameters.AddWithValue("actor", actor);
        _ = declaring.Parameters.AddWithValue("scope", actor.StartsWith("system", StringComparison.Ordinal) ? "system" : string.Empty);
        return declaring;
    }

    /// <summary>The sample gives a text only in the transaction that recorded the reading of it.</summary>
    private static NpgsqlBatchCommand Recording(string item)
    {
        var recording = new NpgsqlBatchCommand(
            "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason) VALUES (NULL, true, 'item_text', @item, 'pseudonymized_text_read', 'content_read')");
        _ = recording.Parameters.AddWithValue("item", long.Parse(item, CultureInfo.InvariantCulture));
        return recording;
    }

    /// <summary>The reading with its values in place, and the clock at the moment of the seeding, so that the same reading answers alike twice.</summary>
    [SuppressMessage("Security", "CA2100", Justification = "The statement is a constant of the system with the values of this class in the place of its parameters, never input.")]
    private NpgsqlBatchCommand Reading(string name, Dictionary<string, string?> values)
    {
        var statement = Placeholder().Replace(statements[name], match => values[match.Groups[1].Value] is { } value ? $"'{value}'" : "NULL")
            .Replace("pg_catalog.clock_timestamp()", $"'{at}'::timestamptz", StringComparison.Ordinal);
        // nosemgrep: sql-concatenation-csharp a constant of the system with the values of this class in the place of its parameters.
        return new NpgsqlBatchCommand($"SELECT to_jsonb(answered)::text FROM ({statement}) AS answered");
    }
}
