using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json.Nodes;
using Core.Persistence.Content;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// Every reading the system exposes, taken from <see cref="ContentQueries.All"/> and asked over the two populated domains. A reading is asked as each actor and with the keys of each turn until one brings
/// something of its domain; a parameter with no value here stops the test, so that a reading that comes in is given one.
/// </summary>
[SuppressMessage("Major Bug", "S3453", Justification = "CreateAsync instantiates it; the constructor is private because the creation waits for the database.")]
internal sealed partial class DomainReads : IAsyncDisposable
{
    private static readonly string[] Actors = ["system:guarantee_check", "system:draft_discard", "person:1", "person:3", "person:4"];

    private readonly ScratchDatabase database;
    private readonly string at;

    private DomainReads(ScratchDatabase database, string at) => (this.database, this.at) = (database, at);

    /// <summary>The name of every reading, in order.</summary>
    public static IReadOnlyList<string> Names { get; } =
        [.. ContentQueries.All.Keys.Where(name => name.StartsWith("Read", StringComparison.Ordinal)).Order(StringComparer.Ordinal)];

    [SuppressMessage("Reliability", "CA2000", Justification = "The readings take the database and let go of it with themselves.")]
    public static async Task<DomainReads> CreateAsync()
    {
        var database = await ScratchDatabase.MigratedAsync();
        return new DomainReads(database, await PopulatedDomain.SeedAsync(database));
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
                var own = await AnswerAsync(connection, name, domain, asking);
                if (Brings(own) && !own.SequenceEqual(await AnswerAsync(connection, name, PopulatedDomain.Empty, asking), StringComparer.Ordinal))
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
            foreach (var (name, asking) in askings.SelectMany(each => each).SelectMany(found => Actors.Select(actor => (found.Key, found.Value with { Actor = actor }))))
            {
                answers.Add($"{connection.UserName} {name} {asking.Domain} {asking.Actor}", string.Join('\n', (await AnswerAsync(connection, name, declared, asking)).Order(StringComparer.Ordinal)));
            }
        }

        return answers;
    }

    /// <summary>Takes away everything the domain holds.</summary>
    public Task RemoveAsync(int domain) => PopulatedDomain.RemoveAsync(database, domain);

    public ValueTask DisposeAsync() => database.DisposeAsync();

    private static bool Brings(IReadOnlyList<string> rows) => rows.Count > 0 && JsonNode.Parse(rows[0])!.AsObject().Any(column => column.Value is not null);

    /// <summary>The rows of the reading, each as the database writes it, in a transaction that declares the actor and the domain as the host does and is taken back.</summary>
    [SuppressMessage("Security", "CA2100", Justification = "The statement is a constant of the system with the values of this class in the place of its parameters, never input.")]
    private async Task<IReadOnlyList<string>> AnswerAsync(NpgsqlConnection connection, string name, int? declared, Asking asking)
    {
        var token = TestContext.Current.CancellationToken;
        var values = ValuesOf(asking);
        await using var transaction = await connection.BeginTransactionAsync(token);
        await using (var declaring = new NpgsqlCommand(
            "SELECT set_config('app.domain', @domain, true), set_config('app.actor', @actor, true), set_config('app.content_scope', @scope, true)", connection, transaction))
        {
            _ = declaring.Parameters.AddWithValue("domain", declared?.ToString(CultureInfo.InvariantCulture) ?? string.Empty);
            _ = declaring.Parameters.AddWithValue("actor", asking.Actor);
            _ = declaring.Parameters.AddWithValue("scope", asking.Actor.StartsWith("system", StringComparison.Ordinal) ? "system" : string.Empty);
            _ = await declaring.ExecuteNonQueryAsync(token);
        }

        if (name == nameof(ContentQueries.ReadSampleText))
        {
            await RecordReadingAsync(connection, values["item"]!);
        }

        // The clock stands at the moment of the seeding, so that the same reading answers alike twice.
        var statement = Placeholder().Replace(ContentQueries.All[name], match => values[match.Groups[1].Value] is { } value ? $"'{value}'" : "NULL")
            .Replace("pg_catalog.clock_timestamp()", $"'{at}'::timestamptz", StringComparison.Ordinal);
        // nosemgrep: sql-concatenation-csharp a constant of the system with the values of this class in the place of its parameters.
        await using var command = new NpgsqlCommand($"SELECT to_jsonb(answered)::text FROM ({statement}) AS answered", connection, transaction);
        await using var reader = await command.ExecuteReaderAsync(token);
        var rows = new List<string>();
        while (await reader.ReadAsync(token))
        {
            rows.Add(reader.GetString(0));
        }

        return rows;
    }

    /// <summary>The sample gives a text only in the transaction that recorded the reading of it.</summary>
    private static async Task RecordReadingAsync(NpgsqlConnection connection, string item)
    {
        await using var command = new NpgsqlCommand(
            "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason) VALUES (NULL, true, 'item_text', @item, 'pseudonymized_text_read', 'content_read')",
            connection);
        _ = command.Parameters.AddWithValue("item", long.Parse(item, CultureInfo.InvariantCulture));
        _ = await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }
}
