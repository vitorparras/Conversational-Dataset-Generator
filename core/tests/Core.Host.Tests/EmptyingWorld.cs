using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Core.Host.Endpoints;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Host.Tests;

/// <summary>
/// A migrated database of its own with two domains, a curator, an annotator, an auditor, a person who annotates in the first domain and curates in the second, and one item with
/// content in the first domain, put in by the owner.
/// </summary>
internal sealed class EmptyingWorld : IAsyncDisposable
{
    internal const long Item = 1;

    private static readonly string WithContent =
        "INSERT INTO content.item_text (domain_id, batch_id, raw_text, sanitized_text, pseudonymized_text, dek_epoch, dek_wrapped, sanitization_version, sanitization_trail, "
        + $"sanitization_counts) VALUES (1, 1, '\x01', '\x02', '\x05', 1, '\x03', '{ItemTexts.Version}', '\x04', '{{0}}')";

    // An item holds a pseudonymized text only with a map of its own written in the same transaction, which the batch of statements is; the map is looked for at the commit, under
    // the row policy, so the domain is declared for the transaction alone and is still declared then.
    private const string MapOfTheItem =
        "INSERT INTO content.reversal_map (domain_id, batch_id, item_id, entries, dek_epoch, dek_wrapped) SELECT domain_id, batch_id, id, '\x06', 1, '\x07' FROM content.item_text";

    private const string PersonOf = "SELECT id FROM public.person WHERE name = @name";

    private const string OtherCurator = "INSERT INTO public.person (name, function_name) VALUES ('zqx-curator-b', 'Curadoria do acervo')";

    private const string OtherCuratorGrants =
        "INSERT INTO public.domain_grant (person_id, domain_id, expires_at, purpose, term_reference, function_name) "
        + "SELECT id, domain, now() + interval '30 days', 'zqx-finalidade: os testes', 'zqx-termo/1', function FROM public.person, "
        + "(VALUES (1, 'Anotação'), (2, 'Curadoria do acervo')) AS granted (domain, function) WHERE name = 'zqx-curator-b'";

    /// <summary>The name of the first domain the world puts in.</summary>
    internal const string FirstDomain = "zqx-domain-a";

    private readonly ScratchDatabase database;

    internal EmptyingWorld(ScratchDatabase database, NpgsqlDataSource source, long[] people)
    {
        this.database = database;
        Source = source;
        Desk = ItemEmptyingDesk.On(source);
        Curator = people[0];
        Annotator = people[1];
        Auditor = people[2];
        CuratorOfTheOtherDomain = people[3];
    }

    internal NpgsqlDataSource Source { get; }

    internal ScratchDatabase Database => database;

    internal ItemEmptyingDesk Desk { get; }

    internal long Curator { get; }

    internal long Annotator { get; }

    internal long CuratorOfTheOtherDomain { get; }

    internal long Auditor { get; }

    internal static async Task<EmptyingWorld> CreateAsync()
    {
        var database = await ScratchDatabase.MigratedAsync();
        await database.RunAsOwnerAsync(
            $"INSERT INTO public.domain (name) VALUES ('{FirstDomain}'), ('zqx-domain-b')",
            "INSERT INTO public.person (name, function_name) VALUES ('zqx-annotator', 'Anotação'), ('zqx-curator', 'Curadoria do acervo'), ('zqx-auditor', 'Auditoria')");
        await database.RunAsOwnerAsync([.. SeededGrants.FollowingTheRegistry, OtherCurator, OtherCuratorGrants]);
        await database.RunAsOwnerAsync(
        [
            .. SeededBatches.Statements(1, 2), "SELECT set_config('app.actor', 'system:copy', true), set_config('app.domain', '1', true)", ItemTexts.VersionRow(1), WithContent, MapOfTheItem,
        ]);
        long[] people =
        [
            await PersonIdAsync(database, "zqx-curator"),
            await PersonIdAsync(database, "zqx-annotator"),
            await PersonIdAsync(database, "zqx-auditor"),
            await PersonIdAsync(database, "zqx-curator-b"),
        ];
        return new EmptyingWorld(database, NpgsqlDataSource.Create(database.AppConnectionString), people);
    }

    public async ValueTask DisposeAsync()
    {
        await Source.DisposeAsync();
        await database.DisposeAsync();
    }

    /// <summary>
    /// Puts, as the owner, more items with content and a map of their own in a batch of the first domain, the one of the world unless another is given, with the pseudonymized text
    /// given as it is stored.
    /// </summary>
    internal Task AddItemsAsync(int count, long batch = 1, string pseudonymized = "\x05") =>
        database.RunAsOwnerAsync(
            "SELECT set_config('app.actor', 'system:copy', true), set_config('app.domain', '1', true)",
            "INSERT INTO content.item_text (domain_id, batch_id, raw_text, sanitized_text, pseudonymized_text, dek_epoch, dek_wrapped, sanitization_version, sanitization_trail, "
            + $"sanitization_counts) SELECT 1, {batch}, '\x01', '\x02', '{pseudonymized}', 1, '\x03', '{ItemTexts.Version}', '\x04', '{{0}}' FROM generate_series(1, {count})",
            "INSERT INTO content.reversal_map (domain_id, batch_id, item_id, entries, dek_epoch, dek_wrapped) SELECT domain_id, batch_id, id, '\x06', 1, '\x07' FROM content.item_text t "
            + "WHERE NOT EXISTS (SELECT 1 FROM content.reversal_map m WHERE m.item_id = t.id)");

    /// <summary>Runs the statements as the owner, in one transaction, over the database of the world.</summary>
    internal Task RunAsOwnerAsync(params string[] statements) => database.RunAsOwnerAsync(statements);

    /// <summary>Seeds, as the owner, another batch accepted in the first domain, and answers its identifier.</summary>
    internal async Task<long> AddBatchAsync()
    {
        await database.RunAsOwnerAsync(SeededBatches.Statements(1));
        return long.Parse((await StoredAsync("SELECT pg_sequence_last_value(pg_get_serial_sequence('content.ingestion_batch', 'id'))::text")).Single(), CultureInfo.InvariantCulture);
    }

    internal Task<EmptyingResult> EmptyAsync(long person, EmptyingMotive motive, string protocol, int domain = 1) =>
        Desk.EmptyAsync(person, new ItemEmptyingDesk.EmptyingRequest(domain, Item, motive, protocol), TestContext.Current.CancellationToken);

    /// <summary>A person of the evaluation, with the name given, put in by the owner and granted each domain given with that function.</summary>
    internal async Task<long> EvaluatorAsync(string name, params string[] domains)
    {
        await database.RunAsOwnerAsync($"INSERT INTO public.person (name, function_name) VALUES ('{name}', 'Avaliação')");
        var person = await PersonIdAsync(database, name);
        foreach (var domain in domains)
        {
            await SeededGrants.GrantAsync(database, person, domain, "Avaliação");
        }

        return person;
    }

    /// <summary>The first column of what the query given reads, as the owner reads it.</summary>
    internal Task<IReadOnlyList<string>> StoredAsync(string query) => database.FirstColumnAsOwnerAsync(query);

    [SuppressMessage("Security", "CA2100", Justification = "The statement is a literal, never input.")]
    private static async Task<long> PersonIdAsync(ScratchDatabase database, string name)
    {
        await using var connection = new NpgsqlConnection(database.OwnerConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(PersonOf, connection);
        _ = command.Parameters.AddWithValue("name", name);
        return (long)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }
}
