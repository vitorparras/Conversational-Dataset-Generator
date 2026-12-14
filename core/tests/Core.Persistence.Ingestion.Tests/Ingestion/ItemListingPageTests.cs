using System.Globalization;
using Core.Ingestion.Contracts.Reversal;
using Core.Persistence.Content;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Content.Reversal;
using Core.Persistence.Content.Writing;
using Core.Persistence.Custody;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Content;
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
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static ContentActor Actor => ContentActor.Of(SystemWork.GuaranteeCheck);

    private static int OnePagePerItem(long items) => (int)Math.Max(items, 1);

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
        await using var dataSource = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Username=u;Password=p;Database=d");
        var listing = new ItemListing(dataSource);

        var refused = Assert.Throws<ArgumentOutOfRangeException>(() => { _ = listing.PageAsync(Actor, 1, new CollectionFilter { Skip = skip, Take = take }, Token); });

        Assert.Equal(named, refused.ParamName);
    }

    [Fact]
    public async Task PageAndTotalsWithoutActorDomainOrFilterAreRefusedAtTheCallItself()
    {
        await using var dataSource = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Username=u;Password=p;Database=d");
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

    [Fact]
    public async Task CountedPageWithoutActorDomainFilterSizeOrCountOfPagesIsRefusedAtTheCallItself()
    {
        await using var dataSource = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Username=u;Password=p;Database=d");
        var listing = new ItemListing(dataSource);
        var filter = new CollectionFilter();

        string?[] named =
        [
            Assert.Throws<ArgumentNullException>(() => { _ = listing.CountedPageAsync(null!, 1, filter, 1, OnePagePerItem, Token); }).ParamName,
            Assert.Throws<ArgumentOutOfRangeException>(() => { _ = listing.CountedPageAsync(Actor, 0, filter, 1, OnePagePerItem, Token); }).ParamName,
            Assert.Throws<ArgumentNullException>(() => { _ = listing.CountedPageAsync(Actor, 1, null!, 1, OnePagePerItem, Token); }).ParamName,
            Assert.Throws<ArgumentOutOfRangeException>(() => { _ = listing.CountedPageAsync(Actor, 1, new CollectionFilter { Take = 0 }, 1, OnePagePerItem, Token); }).ParamName,
            Assert.Throws<ArgumentOutOfRangeException>(() => { _ = listing.CountedPageAsync(Actor, 1, new CollectionFilter { Take = 102 }, 1, OnePagePerItem, Token); }).ParamName,
            Assert.Throws<ArgumentNullException>(() => { _ = listing.CountedPageAsync(Actor, 1, filter, 1, null!, Token); }).ParamName,
        ];

        Assert.Equal(["actor", "domainId", "filter", "filter.Take", "filter.Take", "pagesOf"], named);
    }

    [DatabaseFact]
    public async Task CountedPageGivesTheTotalsAndThePageAskedAndTheLastForOnePastIt()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var (_, older, newer, _, last) = await StockAsync(world);
        var listing = new ItemListing(world.DataSource);

        Task<CollectionPage> PageAsync(int asked) => listing.CountedPageAsync(Actor, IngestionWorld.Domain, new CollectionFilter { Skip = 2, Take = 1 }, asked, OnePagePerItem, Token);

        var (first, second, past) = (await PageAsync(0), await PageAsync(2), await PageAsync(99));

        Assert.All(new[] { first, second, past }, page => Assert.Equal(new CollectionTotals(3, 2), page.Totals));
        Assert.Equal([(1, last), (2, newer), (3, older)], new[] { first, second, past }.Select(page => (page.Page, Assert.Single(page.Rows).Id)));
    }

    [DatabaseFact]
    public async Task EmptiedItemAndItemWithAReversalWaitingAreMarkedAndFilteredByCondition()
    {
        await using var world = await IngestionWorld.CreateAsync();
        using var custody = SyntheticCustody.Holding(["texto-bruto/1/v1", "mapa-reversao/1/v1"]);
        var batch = await IngestionWorld.OpenAsync(world);
        var held = await MarkedAsync(world, custody, batch, ItemTexts.Marker());
        var emptied = await MarkedAsync(world, custody, batch, ItemTexts.Marker());
        var marker = ItemTexts.Marker();
        var asked = await MarkedAsync(world, custody, batch, marker);
        Assert.Equal(BatchOutcome.Accepted, (await IngestionWorld.AcceptAsync(world, batch)).Outcome);
        var curator = await world.PersonAsync("zqx-curator");
        var emptying = await new ContentEmptier(world.DataSource).EmptyAsync(
            new ItemEmptying(ContentActor.Person(curator), IngestionWorld.Domain, emptied, EmptyingMotive.ContractRequirement, "PROT-2026/0611"), Token);
        var draft = new ReversalRequestDraft { Item = asked.ToString(CultureInfo.InvariantCulture), Marker = marker, Term = "30", Reason = "zqx-porque", Use = "zqx-uso" };
        var request = await new ReversalRequests(world.DataSource, custody.Content, TimeProvider.System).AskAsync(IngestionWorld.Domain, curator, draft, Token);
        Assert.Equal((EmptyingOutcome.Emptied, ReversalOutcome.Recorded), (emptying.Outcome, request.Outcome));
        var listing = new ItemListing(world.DataSource);

        async Task<IEnumerable<(long, CollectionCondition)>> PageAsync(CollectionCondition? condition) =>
            (await listing.PageAsync(Actor, IngestionWorld.Domain, new CollectionFilter { Condition = condition }, Token)).Select(entry => (entry.Id, entry.Condition));

        Assert.Equal([(asked, CollectionCondition.Reversal), (emptied, CollectionCondition.Emptied), (held, CollectionCondition.Held)], await PageAsync(null));
        Assert.Equal([(emptied, CollectionCondition.Emptied)], await PageAsync(CollectionCondition.Emptied));
        Assert.Equal([(asked, CollectionCondition.Reversal)], await PageAsync(CollectionCondition.Reversal));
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

    private static async Task<long> MarkedAsync(BatchesWorld world, SyntheticCustody custody, long batch, string marker) =>
        (await new ContentWriter(world.DataSource, custody.Content).As(ContentActor.Of(SystemWork.GuaranteeCheck)).AddPseudonymizedItemAsync(
            IngestionWorld.Domain,
            batch,
            new NewItemText("texto bruto zqx", marker, [])
            {
                Sanitization = ItemTexts.Sanitization("texto sanitizado zqx"),
                Map = [new NewMapEntry(marker, "original sintetico zqx", false, OccurrenceDestination.Pseudonymize)],
            },
            Token)).ItemId!.Value;
}
