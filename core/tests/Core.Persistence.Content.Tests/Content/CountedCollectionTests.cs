using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.RegularExpressions;
using Core.Persistence.Content;
using Core.Persistence.Ingestion;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using NpgsqlTypes;

namespace Core.Persistence.Tests.Content;

/// <summary>The counted page of the stock: the function of who reads it is judged where it is read, and how far each annotation is is counted once, whatever the size of the stock.</summary>
[Trait("Category", "Database")]
public sealed class CountedCollectionTests
{
    private const int Stock = 2000;
    private const int PageSize = 50;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task OnlyTheCurationOfTheDomainReadsTheCountedPage()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await world.ItemAsync();

        var curating = new[] { await ReadAsync(world, world.Curator, null), await ReadAsync(world, world.Curator, CollectionAnnotation.None) };
        var others = new[]
        {
            await ReadAsync(world, world.First, null), await ReadAsync(world, world.First, CollectionAnnotation.None),
            await ReadAsync(world, world.Arbiter, null), await ReadAsync(world, world.Arbiter, CollectionAnnotation.None),
        };

        Assert.All(curating, read => Assert.Equal($"1/1: {item}", read));
        Assert.All(others, read => Assert.Equal("0/0: ", read));
    }

    [DatabaseFact]
    public async Task PagePastTheLastIsTheLastWithTheTotalsOfTheWholeFilter()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var (first, second, third) = (await world.ItemAsync(), await world.ItemAsync(), await world.ItemAsync());
        var collection = new ItemListing(world.Content.DataSource);

        var pages = new List<(int Page, long Items, string Rows)>();
        foreach (var asked in new[] { 0, 1, 2, 9, int.MaxValue })
        {
            var read = await collection.CountedPageAsync(
                ContentActor.Person(world.Curator), 1, new CollectionFilter { Take = 2 }, asked, items => (int)Math.Max(1, (items + 1) / 2), Token);
            pages.Add((read.Page, read.Totals.Items, string.Join(',', read.Rows.Select(row => row.Id))));
        }

        var (newest, last) = ((1, 3L, $"{third},{second}"), (2, 3L, $"{first}"));
        Assert.Equal([newest, newest, last, last, last], pages);
    }

    [Fact]
    public void FilterByHowFarTheAnnotationIsRunsOnceForTheTotalsAndThePage() =>
        Assert.Equal(
            (1, 1),
            (Regex.Count(ContentQueries.ReadCountedCollection, "AS MATERIALIZED", RegexOptions.None, TimeSpan.FromSeconds(1)),
                Regex.Count(ContentQueries.ReadCountedCollection, @"@standing = \(", RegexOptions.None, TimeSpan.FromSeconds(1))));

    // What is counted is the work, not the time: how many times the database went to the annotations. Nobody annotated, so each item is looked at once and no more.
    [DatabaseFact]
    public async Task AnnotationsOfALargeStockAreLookedAtOnceForEachItemFilteredAndForThePageAloneWithoutFilter()
    {
        await using var world = await ContentWorld.CreateAsync();
        await world.Database.RunAsOwnerAsync(ItemTexts.Rows(1, Stock));

        var filtered = await AnnotationReadingsAsync(world, "none");
        var unfiltered = await AnnotationReadingsAsync(world, null);

        Assert.Equal((Stock, PageSize), (filtered, unfiltered));
    }

    private static async Task<string> ReadAsync(AssignmentWorld world, long reader, CollectionAnnotation? annotation)
    {
        var page = await new ItemListing(world.Content.DataSource).CountedPageAsync(
            ContentActor.Person(reader), 1, new CollectionFilter { Annotation = annotation }, 1, _ => 1, Token);
        return $"{page.Totals.Items}/{page.Totals.Batches}: {string.Join(',', page.Rows.Select(row => row.Id))}";
    }

    [SuppressMessage("Security", "CA2100", Justification = "The statement is a constant of the product, never input.")]
    private static async Task<long> AnnotationReadingsAsync(ContentWorld world, string? standing)
    {
        await using var transaction = await ContentTransaction.BeginAsync(world.DataSource, ContentActor.Of(SystemWork.Assignment), 1, Token);
        // nosemgrep: sql-concatenation-csharp joins EXPLAIN to a constant of the product, never input.
        await using var command = transaction.CreateCommand("EXPLAIN (ANALYZE, FORMAT JSON) " + ContentQueries.ReadCountedCollection);
        (string Name, NpgsqlDbType Type, object? Value)[] values =
        [
            ("item", NpgsqlDbType.Bigint, null), ("batch", NpgsqlDbType.Bigint, null), ("condition", NpgsqlDbType.Text, null), ("form", NpgsqlDbType.Text, null),
            ("origin", NpgsqlDbType.Text, null), ("submitter", NpgsqlDbType.Bigint, null), ("standing", NpgsqlDbType.Text, standing),
            ("annotation", NpgsqlDbType.Text, PersonFunctions.Annotation), ("take", NpgsqlDbType.Integer, PageSize), ("skip", NpgsqlDbType.Integer, 0),
        ];
        foreach (var (name, type, value) in values)
        {
            _ = command.Parameters.AddWithValue(name, type, value ?? DBNull.Value);
        }

        using var plan = JsonDocument.Parse((string)(await command.ExecuteScalarAsync(Token))!);
        return ReadingsOf(plan.RootElement[0].GetProperty("Plan"));
    }

    // Every step of the plan over the table of the annotations, as many times as it ran.
    private static long ReadingsOf(JsonElement step) =>
        (step.TryGetProperty("Relation Name", out var relation) && relation.ValueEquals("annotation") ? step.GetProperty("Actual Loops").GetInt64() : 0)
        + (step.TryGetProperty("Plans", out var inner) ? inner.EnumerateArray().Sum(ReadingsOf) : 0);
}
