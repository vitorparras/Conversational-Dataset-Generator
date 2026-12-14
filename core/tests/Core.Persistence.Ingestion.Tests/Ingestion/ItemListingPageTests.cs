using Core.Persistence.Content;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Ingestion;

/// <summary>
/// The list of the stock, in the project the mutation of the area runs: arguments refused at the call, each limit of the page by its own case, the entries of accepted batches the newest first
/// with their batch, form and condition, filtered by item, batch, condition and form, and the totals over all the pages.
/// </summary>
[Trait("Category", "Database")]
public sealed class ItemListingPageTests
{
    private const string Unreachable = "Host=127.0.0.1;Port=1;Username=u;Password=p;Database=d";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static ContentActor Actor => ContentActor.Of(SystemWork.GuaranteeCheck);

    [Fact]
    public void ListIsNotReadWithoutASourceOfConnections()
    {
        var refused = Assert.Throws<ArgumentNullException>(() => new ItemListing(null!));

        Assert.Equal("dataSource", refused.ParamName);
    }

    [Theory]
    [InlineData(-1, 50, "filter.Skip")]
    [InlineData(1_000_001, 50, "filter.Skip")]
    [InlineData(0, 0, "filter.Take")]
    [InlineData(0, 102, "filter.Take")]
    public async Task PageOutsideItsLimitsIsRefusedAtTheCallItselfBeforeAnyTask(int skip, int take, string named)
    {
        await using var dataSource = NpgsqlDataSource.Create(Unreachable);
        var listing = new ItemListing(dataSource);

        var refused = Assert.Throws<ArgumentOutOfRangeException>(() => { _ = listing.PageAsync(Actor, 1, new CollectionFilter { Skip = skip, Take = take }, Token); });

        Assert.Equal(named, refused.ParamName);
    }

    [Fact]
    public async Task PageAndTotalsWithoutActorDomainOrFilterAreRefusedAtTheCallItself()
    {
        await using var dataSource = NpgsqlDataSource.Create(Unreachable);
        var listing = new ItemListing(dataSource);
        var filter = new CollectionFilter();

        string?[] named =
        [
            Assert.Throws<ArgumentNullException>(() => { _ = listing.PageAsync(null!, 1, filter, Token); }).ParamName,
            Assert.Throws<ArgumentOutOfRangeException>(() => { _ = listing.PageAsync(Actor, 0, filter, Token); }).ParamName,
            Assert.Throws<ArgumentNullException>(() => { _ = listing.PageAsync(Actor, 1, null!, Token); }).ParamName,
            Assert.Throws<ArgumentNullException>(() => { _ = listing.TotalsAsync(null!, 1, filter, Token); }).ParamName,
            Assert.Throws<ArgumentOutOfRangeException>(() => { _ = listing.TotalsAsync(Actor, 0, filter, Token); }).ParamName,
            Assert.Throws<ArgumentNullException>(() => { _ = listing.TotalsAsync(Actor, 1, null!, Token); }).ParamName,
        ];

        Assert.Equal(["actor", "domainId", "filter", "actor", "domainId", "filter"], named);
    }

    [DatabaseFact]
    public async Task EntriesOfAcceptedBatchesComeTheNewestFirstWithTheirBatchFormAndCondition()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var (comments, older, newer, plain, last) = await StockAsync(world);

        var page = await new ItemListing(world.DataSource).PageAsync(Actor, IngestionWorld.Domain, new CollectionFilter(), Token);

        Assert.Equal(
            [(last, plain, null), (newer, comments, "comment"), (older, comments, "comment")],
            page.Select(entry => (entry.Id, entry.Batch, entry.Form)));
        Assert.All(page, entry => Assert.Equal(CollectionCondition.Held, entry.Condition));
    }

    [DatabaseFact]
    public async Task EachFilterAndEachPageBoundIsTheOneGiven()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var (comments, older, newer, _, last) = await StockAsync(world);
        var listing = new ItemListing(world.DataSource);

        async Task<long[]> IdsAsync(CollectionFilter filter) => [.. (await listing.PageAsync(Actor, IngestionWorld.Domain, filter, Token)).Select(entry => entry.Id)];

        Assert.Equal([older], await IdsAsync(new CollectionFilter { Item = older }));
        Assert.Equal([newer, older], await IdsAsync(new CollectionFilter { Batch = comments }));
        Assert.Equal([newer, older], await IdsAsync(new CollectionFilter { Form = "comment" }));
        Assert.Equal([last, newer, older], await IdsAsync(new CollectionFilter { Condition = CollectionCondition.Held }));
        Assert.Empty(await IdsAsync(new CollectionFilter { Condition = CollectionCondition.Emptied }));
        Assert.Equal([newer], await IdsAsync(new CollectionFilter { Skip = 1, Take = 1 }));
        Assert.Equal([older], await IdsAsync(new CollectionFilter { Skip = 2, Take = 5 }));
        Assert.Empty(await IdsAsync(new CollectionFilter { Skip = 1_000_000, Take = 101 }));
    }

    [DatabaseFact]
    public async Task TotalsCountTheItemsAndBatchesOfTheFilterOverAllThePages()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var (comments, _, _, plain, last) = await StockAsync(world);
        var listing = new ItemListing(world.DataSource);

        Task<CollectionTotals> TotalsAsync(CollectionFilter filter) => listing.TotalsAsync(Actor, IngestionWorld.Domain, filter, Token);

        Assert.Equal(new CollectionTotals(3, 2), await TotalsAsync(new CollectionFilter { Skip = 1, Take = 1 }));
        Assert.Equal(new CollectionTotals(2, 1), await TotalsAsync(new CollectionFilter { Batch = comments }));
        Assert.Equal(new CollectionTotals(1, 1), await TotalsAsync(new CollectionFilter { Item = last }));
        Assert.Equal(new CollectionTotals(1, 1), await TotalsAsync(new CollectionFilter { Batch = plain }));
        Assert.Equal(new CollectionTotals(2, 1), await TotalsAsync(new CollectionFilter { Form = "comment" }));
        Assert.Equal(new CollectionTotals(0, 0), await TotalsAsync(new CollectionFilter { Condition = CollectionCondition.Emptied }));
    }

    // A batch that declared the comment form with two items, then a batch that declared none with one, both accepted: the form of an item is the one of its batch when it got none.
    private static async Task<(long Comments, long Older, long Newer, long Plain, long Last)> StockAsync(BatchesWorld world)
    {
        var opened = await IngestionWorld.BatchesOf(world).OpenAsync(new BatchOpening(IngestionWorld.Domain, IngestionWorld.Person, null) { DeclaredForm = "comment" }, Token);
        var comments = opened.BatchId!.Value;
        var older = await IngestionWorld.AddPseudonymizedItemAsync(world, comments);
        var newer = await IngestionWorld.AddPseudonymizedItemAsync(world, comments);
        var plain = await IngestionWorld.OpenAsync(world);
        var last = await IngestionWorld.AddPseudonymizedItemAsync(world, plain);
        Assert.Equal((BatchOutcome.Accepted, BatchOutcome.Accepted), ((await IngestionWorld.AcceptAsync(world, comments)).Outcome, (await IngestionWorld.AcceptAsync(world, plain)).Outcome));
        return (comments, older, newer, plain, last);
    }
}
