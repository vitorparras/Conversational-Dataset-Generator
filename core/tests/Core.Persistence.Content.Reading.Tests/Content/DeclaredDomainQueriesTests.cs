using System.Globalization;
using Core.Persistence.Content;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Content.Reading;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Npgsql;
using NpgsqlTypes;

namespace Core.Persistence.Tests.Content;

/// <summary>The queries that answer from the registry or from the chain, which no row policy closes, answer only for the domain declared.</summary>
[Trait("Category", "Database")]
public sealed class DeclaredDomainQueriesTests
{
    private const string NoDomain = "";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseTheory]
    [InlineData(nameof(ContentQueries.ReadAnnotators))]
    [InlineData(nameof(ContentQueries.ReadItemReadings))]
    [InlineData(nameof(ContentQueries.ReadMaterialReadings))]
    public async Task QueryAnswersInTheDomainDeclaredAndNothingWithNoneDeclared(string query)
    {
        await using var world = await ContentWorld.CreateAsync();
        var (reader, item) = await ReadItemAsync(world);

        var answered = (await AnswersAsync(world, query, "1", reader, item), await AnswersAsync(world, query, NoDomain, reader, item));

        Assert.Equal((true, false), answered);
    }

    [DatabaseTheory]
    [InlineData(nameof(ContentQueries.ReadItemReadings))]
    [InlineData(nameof(ContentQueries.ReadMaterialReadings))]
    public async Task ReadingsOfAnItemOfAnotherDomainAreNotCounted(string query)
    {
        await using var world = await ContentWorld.CreateAsync();
        var (reader, item) = await ReadItemAsync(world);

        var answered = (await AnswersAsync(world, query, "1", reader, item), await AnswersAsync(world, query, "2", reader, item));

        Assert.Equal((true, false), answered);
    }

    [DatabaseFact]
    public async Task WhoAnnotatesOnlyInAnotherDomainIsNotListed()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (reader, item) = await ReadItemAsync(world);
        await world.Database.RunAsOwnerAsync(string.Create(CultureInfo.InvariantCulture, $"UPDATE public.domain_grant SET revoked_at = now() WHERE person_id = {reader} AND domain_id = 2"));
        var curator = await world.PersonAsync("zqx-curator");

        var answered = (
            await AnswersAsync(world, nameof(ContentQueries.ReadAnnotators), "1", curator, item),
            await AnswersAsync(world, nameof(ContentQueries.ReadAnnotators), "2", curator, item));

        Assert.Equal((true, false), answered);
    }

    /// <summary>An item of the first domain, opened once by the one person who annotates, who holds a grant in both domains.</summary>
    private static async Task<(long Reader, long Item)> ReadItemAsync(ContentWorld world)
    {
        var reader = await world.PersonAsync("zqx-active");
        var item = await world.Writer.AddPseudonymizedItemAsync(1, ItemTexts.PseudonymizedItem("bruto zqx", "sanitizado zqx", "pseudonimizado zqx"), Token);
        var read = await world.Reader.ReadAsync(new ContentRead(ContentActor.Person(reader), ContentColumns.PseudonymizedText, 1, item), Token);
        Assert.Equal(ContentReadOutcome.Read, read.Outcome);
        return (reader, item);
    }

    private static async Task<bool> AnswersAsync(ContentWorld world, string query, string domain, long person, long item)
    {
        await using var connection = await world.DataSource.OpenConnectionAsync(Token);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await using var declaring = new NpgsqlCommand(ContentTransaction.Declare, connection, transaction);
        _ = declaring.Parameters.AddWithValue("domain", domain);
        _ = declaring.Parameters.AddWithValue("actor", string.Create(CultureInfo.InvariantCulture, $"person:{person}"));
        _ = await declaring.ExecuteNonQueryAsync(Token);
        await using var command = new NpgsqlCommand(ContentQueries.All[query], connection, transaction);
        _ = command.Parameters.AddWithValue("annotation", PersonFunctions.Annotation);
        _ = command.Parameters.AddWithValue("person", person);
        _ = command.Parameters.AddWithValue("id", item);
        _ = command.Parameters.AddWithValue("target", item);
        _ = command.Parameters.Add(new NpgsqlParameter("ids", AssignmentWriting.IdentifierArray) { Value = new[] { item } });
        await using var reader = await command.ExecuteReaderAsync(Token);
        return await reader.ReadAsync(Token);
    }
}
