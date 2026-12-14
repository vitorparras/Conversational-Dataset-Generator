using Core.Persistence.Content;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Content.Reversal;
using Core.Persistence.Custody;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Reversal;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// The list of the stock (issue 611): the items of the domain of work only, the newest first, each with its batch, entrance, form and condition, and never a word of its material
/// nor a read of the table of the texts.
/// </summary>
[Trait("Category", "Database")]
public sealed class ItemListingTests
{
    private const string ReadingEvents = "SELECT count(*) FROM public.custody_event WHERE step IN ('raw_text_read', 'sanitized_text_read', 'occurrences_read', 'pseudonymized_text_read')";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task CollectionListsOnlyTheActiveDomain()
    {
        await using var world = await ContentWorld.CreateAsync();
        var first = await ItemAsync(world, 1);
        var other = await ItemAsync(world, 2);
        var last = await ItemAsync(world, 1);

        var page = await new ItemListing(world.DataSource).PageAsync(ContentActor.Of(SystemWork.GuaranteeCheck), 1, new CollectionFilter(), Token);
        var otherPage = await new ItemListing(world.DataSource).PageAsync(ContentActor.Of(SystemWork.GuaranteeCheck), 2, new CollectionFilter(), Token);

        Assert.Equal([last, first], page.Select(entry => entry.Id));
        Assert.Equal([other], otherPage.Select(entry => entry.Id));
        Assert.All(page, entry => Assert.Equal((1L, CollectionCondition.Held), (entry.Batch, entry.Condition)));
    }

    [DatabaseFact]
    public async Task CollectionReadsNoTextColumn()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await ItemAsync(world, 1);
        var sealedColumns = ContentColumns.Protected.Select(column => column.Name).Distinct(StringComparer.Ordinal);

        var page = await new ItemListing(world.DataSource).PageAsync(ContentActor.Of(SystemWork.GuaranteeCheck), 1, new CollectionFilter(), Token);

        Assert.Single(page);
        Assert.DoesNotContain("content.item_text", ContentQueries.ReadCollection, StringComparison.Ordinal);
        Assert.Empty(sealedColumns.Where(column => ContentQueries.ReadCollection.Contains(column, StringComparison.Ordinal)));
        Assert.Equal(["Id", "Batch", "Entrance", "Form", "Condition"], typeof(CollectionEntry).GetProperties().Select(property => property.Name));
        Assert.Equal(0L, await world.ScalarAsync(ReadingEvents));
    }

    [DatabaseFact]
    public async Task EmptiedItemAndItemWithAReversalWaitingAreMarkedAndFilteredByCondition()
    {
        await using var world = await ContentWorld.CreateAsync();
        var held = await ItemAsync(world, 1);
        var emptied = await ItemAsync(world, 1);
        var curator = await world.PersonAsync("zqx-curator");
        var emptying = await world.Emptier.EmptyAsync(new ItemEmptying(ContentActor.Person(curator), 1, emptied, EmptyingMotive.ContractRequirement, "PROT-2026/0611"), Token);
        Assert.Equal(EmptyingOutcome.Emptied, emptying.Outcome);
        var (asked, marker) = await ReversalAsks.ItemAsync(world, 1);
        Assert.Equal(ReversalOutcome.Recorded, (await world.ReversalRequests.AskAsync(1, curator, ReversalAsks.Draft(asked, marker), Token)).Outcome);
        var collection = new ItemListing(world.DataSource);

        var all = await collection.PageAsync(ContentActor.Of(SystemWork.GuaranteeCheck), 1, new CollectionFilter(), Token);
        var onlyEmptied = await collection.PageAsync(ContentActor.Of(SystemWork.GuaranteeCheck), 1, new CollectionFilter { Condition = CollectionCondition.Emptied }, Token);
        var onlyReversal = await collection.PageAsync(ContentActor.Of(SystemWork.GuaranteeCheck), 1, new CollectionFilter { Condition = CollectionCondition.Reversal }, Token);

        Assert.Equal([(asked, CollectionCondition.Reversal), (emptied, CollectionCondition.Emptied), (held, CollectionCondition.Held)], all.Select(entry => (entry.Id, entry.Condition)));
        Assert.Equal([emptied], onlyEmptied.Select(entry => entry.Id));
        Assert.Equal([asked], onlyReversal.Select(entry => entry.Id));
    }

    [DatabaseFact]
    public async Task BatchOfAnotherDomainListsNothingAndThePageIsCutByTheServer()
    {
        await using var world = await ContentWorld.CreateAsync();
        var first = await ItemAsync(world, 1);
        var second = await ItemAsync(world, 1);
        var third = await ItemAsync(world, 1);
        _ = await ItemAsync(world, 2);
        var collection = new ItemListing(world.DataSource);

        var ofItsBatch = await collection.PageAsync(ContentActor.Of(SystemWork.GuaranteeCheck), 1, new CollectionFilter { Batch = 1 }, Token);
        var ofTheOtherBatch = await collection.PageAsync(ContentActor.Of(SystemWork.GuaranteeCheck), 1, new CollectionFilter { Batch = 2 }, Token);
        var secondPage = await collection.PageAsync(ContentActor.Of(SystemWork.GuaranteeCheck), 1, new CollectionFilter { Skip = 1, Take = 1 }, Token);
        var lastPage = await collection.PageAsync(ContentActor.Of(SystemWork.GuaranteeCheck), 1, new CollectionFilter { Skip = 2, Take = 2 }, Token);

        Assert.Equal([third, second, first], ofItsBatch.Select(entry => entry.Id));
        Assert.Empty(ofTheOtherBatch);
        Assert.Equal([second], secondPage.Select(entry => entry.Id));
        Assert.Equal([first], lastPage.Select(entry => entry.Id));
    }

    [DatabaseFact]
    public async Task EntranceAndFormComeFromTheItemAndItsBatch()
    {
        await using var world = await ContentWorld.CreateAsync();
        var item = await ItemAsync(world, 1);
        _ = await world.OwnerInDomainAsync(1, "UPDATE content.item_listing SET accommodated_into = 'comment'");

        var entry = Assert.Single(await new ItemListing(world.DataSource).PageAsync(ContentActor.Of(SystemWork.GuaranteeCheck), 1, new CollectionFilter(), Token));

        Assert.Equal((item, "comment", true), (entry.Id, entry.Form, entry.Entrance > DateTimeOffset.UtcNow.AddMinutes(-5)));
    }

    [DatabaseFact]
    public async Task FormFilterKeepsOnlyTheItemsOfThatForm()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await ItemAsync(world, 1);
        var comment = await ItemAsync(world, 1);
        _ = await world.OwnerInDomainAsync(1, "UPDATE content.item_listing SET accommodated_into = 'comment' WHERE item_id = @item", ("item", comment));
        var collection = new ItemListing(world.DataSource);

        var comments = await collection.PageAsync(ContentActor.Of(SystemWork.GuaranteeCheck), 1, new CollectionFilter { Form = "comment" }, Token);
        var documents = await collection.PageAsync(ContentActor.Of(SystemWork.GuaranteeCheck), 1, new CollectionFilter { Form = "document" }, Token);

        Assert.Equal([comment], comments.Select(entry => entry.Id));
        Assert.Empty(documents);
    }

    [DatabaseFact]
    public async Task TotalsCountTheItemsAndBatchesOfTheFilterInTheDomainAlone()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await ItemAsync(world, 1);
        _ = await ItemAsync(world, 1);
        var comment = await ItemAsync(world, 1);
        _ = await ItemAsync(world, 2);
        _ = await world.OwnerInDomainAsync(1, "UPDATE content.item_listing SET accommodated_into = 'comment' WHERE item_id = @item", ("item", comment));
        var collection = new ItemListing(world.DataSource);

        var all = await TotalsAsync(collection, new CollectionFilter { Skip = 1, Take = 1 });
        var comments = await TotalsAsync(collection, new CollectionFilter { Form = "comment" });
        var emptied = await TotalsAsync(collection, new CollectionFilter { Condition = CollectionCondition.Emptied });
        var ofTheOtherBatch = await TotalsAsync(collection, new CollectionFilter { Batch = 2 });

        Assert.Equal(new CollectionTotals(3, 1), all);
        Assert.Equal(new CollectionTotals(1, 1), comments);
        Assert.Equal(new CollectionTotals(0, 0), emptied);
        Assert.Equal(new CollectionTotals(0, 0), ofTheOtherBatch);
        Assert.DoesNotContain("content.item_text", ContentQueries.ReadCollectionTotals, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task TotalsAndPageComeFromTheSameSnapshotWhenTheStockChangesBetweenThem()
    {
        await using var world = await ContentWorld.CreateAsync();
        var first = await ItemAsync(world, 1);
        var second = await ItemAsync(world, 1);
        _ = await world.OwnerInDomainAsync(1, "UPDATE content.item_listing SET accommodated_into = 'comment' WHERE item_id = @item", ("item", first));

        // Between the count and the page, another transaction commits a second comment: the page must not see what the count did not.
        var counted = await new ItemListing(world.DataSource).CountedPageAsync(ContentActor.Of(SystemWork.GuaranteeCheck), 1, new CollectionFilter { Form = "comment" }, 1, items =>
        {
            _ = world.OwnerInDomainAsync(1, "UPDATE content.item_listing SET accommodated_into = 'comment' WHERE item_id = @item", ("item", second)).GetAwaiter().GetResult();
            return 1;
        }, Token);
        var after = await TotalsAsync(new ItemListing(world.DataSource), new CollectionFilter { Form = "comment" });

        Assert.Equal((new CollectionTotals(1, 1), new long[] { first }, new CollectionTotals(2, 1)), (counted.Totals, counted.Rows.Select(entry => entry.Id).ToArray(), after));
    }

    // The item is recorded in the list when it is written, which is while its batch is still open; the stock holds it only once the batch is accepted.
    [DatabaseFact]
    public async Task ItemOfABatchNotAcceptedIsNotListed()
    {
        await using var world = await ContentWorld.CreateAsync();
        var accepted = await ItemAsync(world, 1);
        var waiting = await ItemAsync(world, 1);
        await world.Database.RunAsOwnerAsync(
            "ALTER TABLE content.ingestion_batch DISABLE TRIGGER batch_open_needs_event",
            "SELECT set_config('app.actor', 'system:copy', false), set_config('app.domain', '1', false)",
            "INSERT INTO content.ingestion_batch (domain_id, state, opened_by, condition) SELECT 1, 'open', min(id), 'restrita' FROM public.person",
            "SELECT set_config('app.domain', '', false)",
            "ALTER TABLE content.ingestion_batch ENABLE ALWAYS TRIGGER batch_open_needs_event");
        _ = await world.OwnerInDomainAsync(1, "UPDATE content.item_listing SET batch_id = (SELECT max(id) FROM content.ingestion_batch) WHERE item_id = @item", ("item", waiting));

        var page = await new ItemListing(world.DataSource).PageAsync(ContentActor.Of(SystemWork.GuaranteeCheck), 1, new CollectionFilter(), Token);

        Assert.Equal([accepted], page.Select(entry => entry.Id));
    }

    [Fact]
    public void CollectionWithoutADataSourceIsRefused() =>
        Assert.Throws<ArgumentNullException>(() => new ItemListing(null!));

    private static Task<long> ItemAsync(ContentWorld world, int domainId) =>
        world.Writer.AddPseudonymizedItemAsync(domainId, ItemTexts.PseudonymizedItem("bruto zqx", "sanitizado zqx", "pseudonimizado zqx"), Token);

    private static async Task<CollectionTotals> TotalsAsync(ItemListing collection, CollectionFilter filter) =>
        (await collection.CountedPageAsync(ContentActor.Of(SystemWork.GuaranteeCheck), 1, filter, 1, _ => 1, Token)).Totals;
}
