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
        var reader = await world.PersonAsync("zqx-active");
        var item = await ReadItemAsync(world, reader, 1);

        var inTheDomain = await FirstAsync(world, new Asked(query, "1", reader, item));
        var withNone = await FirstAsync(world, new Asked(query, NoDomain, reader, item));

        Assert.NotNull(inTheDomain);
        Assert.Null(withNone);
    }

    [DatabaseTheory]
    [InlineData(nameof(ContentQueries.ReadAnnotators))]
    [InlineData(nameof(ContentQueries.ReadItemReadings))]
    [InlineData(nameof(ContentQueries.ReadMaterialReadings))]
    public async Task WhoHoldsNoGrantIsAnsweredNothingInTheDomainTheyDeclare(string query)
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await world.PersonAsync("zqx-active");
        var curator = await world.PersonAsync("zqx-curator");
        var item = await ReadItemAsync(world, curator, 1);
        var granted = await FirstAsync(world, new Asked(query, "1", curator, item));
        await world.Database.RunAsOwnerAsync(string.Create(CultureInfo.InvariantCulture, $"UPDATE public.domain_grant SET revoked_at = now() WHERE person_id = {curator} AND domain_id = 1"));

        var without = await FirstAsync(world, new Asked(query, "1", curator, item));

        Assert.NotNull(granted);
        Assert.Null(without);
    }

    [DatabaseTheory]
    [InlineData(nameof(ContentQueries.ReadItemReadings))]
    [InlineData(nameof(ContentQueries.ReadMaterialReadings))]
    public async Task ReadingsOfAnItemOfAnotherDomainAreNotCounted(string query)
    {
        await using var world = await ContentWorld.CreateAsync();
        var reader = await world.PersonAsync("zqx-active");
        var item = await ReadItemAsync(world, reader, 1);
        _ = await ReadItemAsync(world, reader, 2);

        var counted = (await FirstAsync(world, new Asked(query, "1", reader, item)), await FirstAsync(world, new Asked(query, "2", reader, item)));

        Assert.Equal((1L, null), counted);
    }

    [DatabaseFact]
    public async Task ReadingsOfAMaterialCountOnlyTheItemsOfTheDomainDeclared()
    {
        await using var world = await ContentWorld.CreateAsync();
        var reader = await world.PersonAsync("zqx-active");
        var elsewhere = await ReadItemAsync(world, reader, 1);
        var own = await ReadItemAsync(world, reader, 2);

        var counted = await FirstAsync(world, new Asked(nameof(ContentQueries.ReadMaterialReadings), "2", reader, own, elsewhere));

        Assert.Equal(1L, counted);
    }

    [DatabaseFact]
    public async Task WhoAnnotatesOnlyInAnotherDomainIsNotListed()
    {
        await using var world = await ContentWorld.CreateAsync();
        var annotator = await world.PersonAsync("zqx-active");
        var curator = await world.PersonAsync("zqx-curator");
        await world.Database.RunAsOwnerAsync(string.Create(CultureInfo.InvariantCulture, $"UPDATE public.domain_grant SET revoked_at = now() WHERE person_id = {annotator} AND domain_id = 2"));

        var listed = (
            await FirstAsync(world, new Asked(nameof(ContentQueries.ReadAnnotators), "1", curator)),
            await FirstAsync(world, new Asked(nameof(ContentQueries.ReadAnnotators), "2", curator)));

        Assert.Equal((annotator, null), listed);
    }

    /// <summary>An item of the domain, opened once by the person.</summary>
    private static async Task<long> ReadItemAsync(ContentWorld world, long reader, int domain)
    {
        var item = await world.Writer.AddPseudonymizedItemAsync(domain, ItemTexts.PseudonymizedItem("bruto zqx", "sanitizado zqx", "pseudonimizado zqx"), Token);
        var read = await world.Reader.ReadAsync(new ContentRead(ContentActor.Person(reader), ContentColumns.PseudonymizedText, domain, item), Token);
        Assert.Equal(ContentReadOutcome.Read, read.Outcome);
        return item;
    }

    /// <summary>The first column of the first row, null when the query answers none.</summary>
    private static async Task<long?> FirstAsync(ContentWorld world, Asked asked)
    {
        await using var connection = await world.DataSource.OpenConnectionAsync(Token);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await using var declaring = new NpgsqlCommand(ContentTransaction.Declare, connection, transaction);
        _ = declaring.Parameters.AddWithValue("domain", asked.Domain);
        _ = declaring.Parameters.AddWithValue("actor", string.Create(CultureInfo.InvariantCulture, $"person:{asked.Person}"));
        _ = await declaring.ExecuteNonQueryAsync(Token);
        await using var command = new NpgsqlCommand(ContentQueries.All[asked.Query], connection, transaction);
        _ = command.Parameters.AddWithValue("annotation", PersonFunctions.Annotation);
        _ = command.Parameters.AddWithValue("person", asked.Person);
        _ = command.Parameters.AddWithValue("id", asked.Items.FirstOrDefault());
        _ = command.Parameters.AddWithValue("target", asked.Items.FirstOrDefault());
        _ = command.Parameters.Add(new NpgsqlParameter("ids", AssignmentWriting.IdentifierArray) { Value = asked.Items });
        return (long?)await command.ExecuteScalarAsync(Token);
    }

    /// <summary>A query asked with the domain declared, none for the empty one, by the person, for the items, of which the first is the target.</summary>
    private sealed record Asked(string Query, string Domain, long Person, params long[] Items);
}
