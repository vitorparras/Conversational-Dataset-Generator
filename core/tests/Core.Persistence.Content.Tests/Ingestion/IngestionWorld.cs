using System.Diagnostics.CodeAnalysis;
using Core.Persistence.Content.Writing;
using Core.Persistence.Custody;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Ingestion;

/// <summary>The batches over a world that holds none, as the system has them: every write goes through the real writer and the real batches, and the database judges.</summary>
internal static class IngestionWorld
{
    /// <summary>The domain the tests of the batches work in.</summary>
    public const int Domain = 1;

    /// <summary>The person, who is active, that opens the batches.</summary>
    public const long Person = 1;

    /// <summary>The events of the chain, in order, as <c>step:reason:reference</c>, with a dash where there is no reference.</summary>
    public const string Events = "SELECT string_agg(step || ':' || reason || ':' || coalesce(reference, '-'), ',' ORDER BY sequence) FROM public.custody_event";

    /// <summary>How many items and maps the domain declared can read, as <c>items,maps</c>.</summary>
    public const string Reachable = "SELECT (SELECT count(*) FROM content.item_text) || ',' || (SELECT count(*) FROM content.reversal_map)";

    /// <summary>A world with the domains, the people and the chain, and no batch at all.</summary>
    public static Task<ContentWorld> CreateAsync() => ContentWorld.CreateAsync(seeded: false);

    /// <summary>The batches over the application's credential of the world.</summary>
    public static IngestionBatches BatchesOf(ContentWorld world) => new(world.DataSource, TestConditions.Known);

    /// <summary>Opens a batch in the domain of the tests and answers its identifier, after judging that it opened.</summary>
    public static async Task<long> OpenAsync(ContentWorld world)
    {
        var opened = await BatchesOf(world).OpenAsync(new BatchOpening(Domain, Person), TestContext.Current.CancellationToken);
        Assert.Equal(BatchOutcome.Opened, opened.Outcome);
        return opened.BatchId!.Value;
    }

    /// <summary>Adds an item to the batch, as the system does, and answers its identifier.</summary>
    public static Task<long> AddItemAsync(ContentWorld world, long batch) =>
        world.RealWriter.AddItemTextAsync(Domain, batch, ItemTexts.Of("texto bruto sintetico zqx", "texto sanitizado sintetico zqx"), TestContext.Current.CancellationToken);

    /// <summary>
    /// Adds to the batch, as the system does, an item with its pseudonymized text and the map that reverses it, under a marker drawn for the test, and answers its identifier: the item
    /// of a batch the test accepts, since the review marks only an item with the pseudonymized text and the database accepts only a batch whose sample it marked whole (issue 946).
    /// </summary>
    public static Task<long> AddPseudonymizedItemAsync(ContentWorld world, long batch) =>
        AddPseudonymizedItemAsync(world, batch, PseudonymizedTexts.Holding(PseudonymizedTexts.Draw(1)));

    /// <summary>Adds to the batch, as the system does, the pseudonymized item given with its map, and answers its identifier.</summary>
    public static async Task<long> AddPseudonymizedItemAsync(ContentWorld world, long batch, NewItemText item)
    {
        var written = await world.RealWriter.AddPseudonymizedItemAsync(Domain, batch, item, TestContext.Current.CancellationToken);
        return Assert.NotNull(written.ItemId);
    }

    /// <summary>Adds the map of the item to the batch, as the system does, and answers its identifier.</summary>
    public static Task<long> AddMapAsync(ContentWorld world, long batch, long item) =>
        world.RealWriter.AddReversalMapAsync(Domain, new NewReversalMap(batch, item, "mapa sintetico zqx"), TestContext.Current.CancellationToken);

    /// <summary>The batch of the domain of the tests, closed by the system as accepted.</summary>
    public static async Task<BatchResult> AcceptAsync(ContentWorld world, long batch)
    {
        await ReviewedBatches.ReviewCleanAsync(world.DataSource, Domain, batch, Person);
        return await BatchesOf(world).AcceptAsync(new BatchClosing(Domain, batch, CustodyAuthor.System) { Submitter = Person }, TestContext.Current.CancellationToken);
    }

    /// <summary>The batch of the domain of the tests, closed by the system as rejected for the motive.</summary>
    public static Task<BatchResult> RejectAsync(ContentWorld world, long batch, string motive) =>
        BatchesOf(world).RejectAsync(new BatchClosing(Domain, batch, CustodyAuthor.System) { Submitter = Person }, motive, TestContext.Current.CancellationToken);

    /// <summary>Runs the statement as the superuser, with the ordinary triggers off when it goes as a replica, and answers its first value.</summary>
    [SuppressMessage("Security", "CA2100", Justification = "The statements are literals of the calling tests, never input.")]
    public static async Task<object?> AsSuperuserAsync(ContentWorld world, string statement, bool replica, params (string Name, object Value)[] parameters)
    {
        await using var connection = await Sql.OpenAsync(world.Database.SuperuserConnectionString);
        if (replica)
        {
            await using var skip = new NpgsqlCommand("SET session_replication_role = replica", connection);
            _ = await skip.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        await using var command = new NpgsqlCommand(statement, connection);
        foreach (var (name, value) in parameters.Where(parameter => statement.Contains("@" + parameter.Name, StringComparison.Ordinal)))
        {
            _ = command.Parameters.AddWithValue(name, value);
        }

        return await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);
    }
}
