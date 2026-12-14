using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Core.Persistence.Content;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Tests.Integration.Database;

/// <summary>
/// The database alone, with the authorization of the application off: no route, no policy of the host and no check of the code in front of the statement, only the declaration
/// of who asks, which a defect upstream could pair with any domain. Two curators, each granted one domain, and one item in the second domain: what the first one reaches there,
/// and what a transaction that declares no one reaches, is what the second layer holds by itself (#115, CA-5).
/// </summary>
[Trait("Category", "Database")]
public sealed class SecondLayerTests
{
    private const int Other = 2;
    private const string Items = "SELECT count(*) FROM content.item_text";
    private const string WithText = "SELECT count(*) FROM content.item_text WHERE raw_text IS NOT NULL AND emptied_at IS NULL";

    // The statement that empties an item, as the emptying runs it, with nothing of the application before it.
    private const string Emptying =
        "UPDATE content.item_text SET emptied_at = now(), raw_text = NULL, sanitized_text = NULL, dek_epoch = NULL, dek_wrapped = NULL WHERE emptied_at IS NULL";

    private static readonly string Item = "INSERT INTO content.item_text (domain_id, batch_id, raw_text, sanitized_text, dek_epoch, dek_wrapped, sanitization_version, sanitization_trail, "
        + $"sanitization_counts) VALUES (2, 2, '\\x01', '\\x02', 1, '\\x03', '{ItemTexts.Version}', '\\x04', '{{0}}')";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task WithTheApplicationGateOffTheDatabaseStillDenies()
    {
        var (database, first, second) = await WorldAsync();
        await using (database)
        {
            await using var source = NpgsqlDataSource.Create(database.AppConnectionString);

            Assert.Equal((0L, 1L), (await CountAsync(source, ContentActor.Person(first), Items), await CountAsync(source, ContentActor.Person(second), Items)));
        }
    }

    [DatabaseFact]
    public async Task CurationOfAnotherDomainEmptiesNothingEvenPastTheApplication()
    {
        var (database, first, second) = await WorldAsync();
        await using (database)
        {
            await using var source = NpgsqlDataSource.Create(database.AppConnectionString);

            var emptied = await CountAsync(source, ContentActor.Person(first), Emptying);

            Assert.Equal((0L, 1L), (emptied, await CountAsync(source, ContentActor.Person(second), WithText)));
        }
    }

    [DatabaseFact]
    public async Task TransactionWithoutActorIsRefused()
    {
        var (database, _, second) = await WorldAsync();
        await using (database)
        {
            var refused = (await WithoutActorAsync(database.AppConnectionString), await WithoutActorAsync(database.OwnerConnectionString));
            await using var source = NpgsqlDataSource.Create(database.AppConnectionString);

            Assert.Equal(
                ((0L, PostgresErrorCodes.InsufficientPrivilege), (0L, PostgresErrorCodes.InsufficientPrivilege), 1L),
                (refused.Item1, refused.Item2, await CountAsync(source, ContentActor.Person(second), Items)));
        }
    }

    /// <summary>What a transaction that declares the second domain and no actor sees of the items, and the state the database answers its write of one with.</summary>
    [SuppressMessage("Security", "CA2100", Justification = "The statement interpolates only the version of the sanitization the fixtures hold, a constant of the test.")]
    private static async Task<(long Seen, string Refused)> WithoutActorAsync(string connectionString)
    {
        await using var connection = await Sql.OpenAsync(connectionString);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await using (var declare = new NpgsqlCommand("SELECT set_config('app.domain', '2', true)", connection, transaction))
        {
            _ = await declare.ExecuteScalarAsync(Token);
        }

        await using var read = new NpgsqlCommand(Items, connection, transaction);
        var seen = (long)(await read.ExecuteScalarAsync(Token))!;

        // nosemgrep: sql-concatenation-csharp interpolates only the version of the sanitization the fixtures hold, a constant of the test.
        await using var write = new NpgsqlCommand(Item, connection, transaction);
        var refused = await Assert.ThrowsAsync<PostgresException>(() => write.ExecuteNonQueryAsync(Token));
        return (seen, refused.SqlState);
    }

    /// <summary>The count the statement answers, or the rows it changes, in a transaction that declares the actor in the second domain; it commits, so that a change is kept.</summary>
    private static async Task<long> CountAsync(NpgsqlDataSource source, ContentActor actor, string statement)
    {
        await using var transaction = await ContentTransaction.BeginAsync(source, actor, Other, Token);
        await using var command = transaction.CreateCommand(statement);
        var answer = statement.StartsWith("SELECT", StringComparison.Ordinal) ? (long)(await command.ExecuteScalarAsync(Token))! : await command.ExecuteNonQueryAsync(Token);
        await transaction.CommitAsync(Token);
        return answer;
    }

    /// <summary>Two domains with a batch each, a curator granted only the first and one granted only the second, and one item in the second, put in as a copy would put it.</summary>
    private static async Task<(ScratchDatabase Database, long First, long Second)> WorldAsync()
    {
        var database = await ScratchDatabase.MigratedAsync();
        await database.RunAsOwnerAsync(
            "INSERT INTO public.domain (name) VALUES ('zqx-domain-a'), ('zqx-domain-b')",
            $"INSERT INTO public.person (name, function_name) VALUES ('zqx-curator-a', '{PersonFunctions.Curation}'), ('zqx-curator-b', '{PersonFunctions.Curation}')");
        var ids = await database.FirstColumnAsOwnerAsync("SELECT id::text FROM public.person WHERE name IN ('zqx-curator-a', 'zqx-curator-b') ORDER BY name");
        var (first, second) = (long.Parse(ids[0], CultureInfo.InvariantCulture), long.Parse(ids[1], CultureInfo.InvariantCulture));
        await SeededGrants.GrantAsync(database, first, "zqx-domain-a", PersonFunctions.Curation);
        await SeededGrants.GrantAsync(database, second, "zqx-domain-b", PersonFunctions.Curation);
        await database.RunAsOwnerAsync([.. SeededBatches.Statements(1, 2), "SELECT set_config('app.actor', 'system:copy', true), set_config('app.domain', '2', true)", ItemTexts.VersionRow(Other), Item]);
        return (database, first, second);
    }
}
