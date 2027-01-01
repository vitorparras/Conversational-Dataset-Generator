using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Ingestion;

/// <summary>
/// The states of divergence in the list of the stock: each one in the row and by its filter, always of the last campaign the item is in, and never of an item that lost its text.
/// </summary>
[Trait("Category", "Database")]
public sealed class ItemListingDivergenceTests
{
    private const string A = "zqx-cat-a";

    [DatabaseFact]
    public async Task ListingFiltersByEachStateOfDivergence()
    {
        await using var stock = await DivergentStock.CreateAsync(9);
        var items = stock.Items;
        _ = await stock.FirstReadsAsync(items[1], A);
        await stock.BothReadAsync(items[2], A, A);
        await stock.DivergeAsync(items[3]);
        await stock.DivergeAsync(items[4]);
        await stock.ResolveAsync(items[4], chosen: true);
        await stock.DivergeAsync(items[5]);
        await stock.ResolveAsync(items[5], chosen: false);
        await stock.BothReadAsync(items[6], null, null);
        _ = await stock.FirstReadsAsync(items[7], null);
        await stock.BothReadAsync(items[8], A, null);
        await stock.ResolveByTheUndecidedAsync(items[8]);

        var states = await stock.StatesAsync();

        Assert.Equal(
            [
                CollectionAnnotation.None, CollectionAnnotation.Waiting, CollectionAnnotation.Closed, CollectionAnnotation.InDivergence, CollectionAnnotation.Resolved,
                CollectionAnnotation.Undecidable, CollectionAnnotation.Undecidable, CollectionAnnotation.Waiting, CollectionAnnotation.Undecidable,
            ],
            states);
        Assert.Equal([items[0]], await stock.FilteredAsync(CollectionAnnotation.None));
        Assert.Equal([items[1], items[7]], await stock.FilteredAsync(CollectionAnnotation.Waiting));
        Assert.Equal([items[2]], await stock.FilteredAsync(CollectionAnnotation.Closed));
        Assert.Equal([items[3]], await stock.FilteredAsync(CollectionAnnotation.InDivergence));
        Assert.Equal([items[4]], await stock.FilteredAsync(CollectionAnnotation.Resolved));
        Assert.Equal([items[5], items[6], items[8]], await stock.FilteredAsync(CollectionAnnotation.Undecidable));
    }

    // The first is left out of the second campaign; the others are in it, read by two other people or not, and what the first campaign left of them no longer tells.
    [DatabaseFact]
    public async Task StateIsOfTheLastCampaignOfTheItem()
    {
        await using var stock = await DivergentStock.CreateAsync(6);
        var items = stock.Items;
        foreach (var item in items[..4])
        {
            await stock.DivergeAsync(item);
        }

        await stock.BothReadAsync(items[4], null, null);
        await stock.BothReadAsync(items[5], null, null);
        await stock.NextCampaignAsync(otherPeople: true);
        await stock.BothReadAsync(items[2], A, A);
        await stock.BothReadAsync(items[3], null, null);
        await stock.DivergeAsync(items[4]);
        await stock.BothReadAsync(items[5], A, A);
        await stock.LeaveOutAsync(items[0]);

        var states = await stock.StatesAsync();

        Assert.Equal(
            [
                CollectionAnnotation.InDivergence, CollectionAnnotation.Waiting, CollectionAnnotation.Closed, CollectionAnnotation.Undecidable, CollectionAnnotation.InDivergence,
                CollectionAnnotation.Closed,
            ],
            states);
        Assert.Equal([items[0], items[4]], await stock.FilteredAsync(CollectionAnnotation.InDivergence));
    }

    // The last campaign holds the item and expects nothing of anybody: what the one before left, undecided or in divergence, does not come back.
    [DatabaseFact]
    public async Task ItemReadOnlyInAnEarlierCampaignAndExpectedOfNobodyInTheLastIsClosed()
    {
        await using var stock = await DivergentStock.CreateAsync(2);
        await stock.BothReadAsync(stock.Items[0], null, null);
        await stock.DivergeAsync(stock.Items[1]);
        var before = await stock.StatesAsync();
        await stock.NextCampaignAsync(otherPeople: true);
        await stock.TakeFromBothAsync(stock.Items[0]);
        await stock.TakeFromBothAsync(stock.Items[1]);

        var states = await stock.StatesAsync();

        Assert.Equal([CollectionAnnotation.Undecidable, CollectionAnnotation.InDivergence], before);
        Assert.Equal([CollectionAnnotation.Closed, CollectionAnnotation.Closed], states);
    }

    // The second item, on which the two agree, shows that somebody is still to read both.
    [DatabaseFact]
    public async Task DivergenceComesBeforeTheWaitForWhoIsStillToRead()
    {
        await using var stock = await DivergentStock.CreateAsync(2);
        await stock.DivergeAsync(stock.Items[0]);
        await stock.BothReadAsync(stock.Items[1], A, A);
        await stock.ThirdPersonAsync();

        Assert.Equal([CollectionAnnotation.InDivergence, CollectionAnnotation.Waiting], await stock.StatesAsync());
        Assert.Equal([stock.Items[0]], await stock.FilteredAsync(CollectionAnnotation.InDivergence));
    }

    [DatabaseFact]
    public async Task CorrectionDoesNotTakeAnItemOutOfUndecidable()
    {
        await using var stock = await DivergentStock.CreateAsync(1);
        var item = stock.Items[0];
        var first = await stock.FirstReadsAsync(item, null);
        _ = await stock.SecondReadsAsync(item, null);

        _ = await stock.FirstReadsAsync(item, A, corrects: first);

        Assert.Equal([CollectionAnnotation.Undecidable], await stock.StatesAsync());
    }

    // Who already read the item reads it in a later campaign: the database marks the reading as not independent, and it still says whether anybody decided.
    [DatabaseFact]
    public async Task ReadingOfWhoKnewTheItemTellsWhetherAnybodyDecided()
    {
        await using var stock = await DivergentStock.CreateAsync(2);
        await stock.BothReadAsync(stock.Items[0], A, A);
        await stock.BothReadAsync(stock.Items[1], null, null);
        await stock.NextCampaignAsync(otherPeople: false);
        await stock.BothReadAsync(stock.Items[0], null, null);
        await stock.BothReadAsync(stock.Items[1], A, A);

        Assert.Equal([CollectionAnnotation.Undecidable, CollectionAnnotation.Closed], await stock.StatesAsync());
    }

    // The first two read every item before and the third did not, so that only the reading of the third is independent. In the last item who decided did it in a correction.
    [DatabaseFact]
    public async Task StockAndProgressSayTheSameOfAnItemOnlyWhoKnewItDecided()
    {
        await using var stock = await DivergentStock.CreateAsync(4);
        var items = stock.Items;
        foreach (var item in items)
        {
            await stock.BothReadAsync(item, null, null);
        }

        await stock.NextCampaignAsync(otherPeople: false);
        await stock.ThirdPersonAsync();
        await stock.BothReadAsync(items[0], A, null);
        await stock.BothReadAsync(items[1], null, null);
        await stock.BothReadAsync(items[2], null, null);
        var first = await stock.FirstReadsAsync(items[3], null);
        _ = await stock.SecondReadsAsync(items[3], null);
        _ = await stock.FirstReadsAsync(items[3], A, corrects: first);
        foreach (var (item, category) in items.Zip([null, null, A, null]))
        {
            _ = await stock.ThirdReadsAsync(item, category);
        }

        Assert.Equal([CollectionAnnotation.Closed, CollectionAnnotation.Undecidable, CollectionAnnotation.Closed, CollectionAnnotation.Undecidable], await stock.StatesAsync());
        Assert.Equal([true, false, true, false], await stock.DecidedAsync());
        Assert.Equal(items.Order(), await stock.MeasuredAsync());
    }

    [DatabaseFact]
    public async Task SecondReadingOfAnItemThatCameBackDoesNotTakeItOutOfUndecidable()
    {
        await using var stock = await DivergentStock.CreateAsync(1);
        var item = stock.Items[0];
        await stock.BothReadAsync(item, null, null);
        await stock.ReturnToFirstAsync(item);

        _ = await stock.FirstReadsAsync(item, A);

        Assert.Equal([CollectionAnnotation.Undecidable], await stock.StatesAsync());
        Assert.Equal([false], await stock.DecidedAsync());
    }

    [DatabaseTheory]
    [InlineData(CollectionAnnotation.InDivergence, true)]
    [InlineData(CollectionAnnotation.Resolved, true)]
    [InlineData(CollectionAnnotation.Undecidable, true)]
    [InlineData(CollectionAnnotation.Undecidable, false)]
    public async Task EmptiedItemIsInNoneOfTheStatesOfDivergence(CollectionAnnotation state, bool diverged)
    {
        await using var stock = await DivergentStock.CreateAsync(1);
        var item = stock.Items[0];
        await stock.BothReadAsync(item, diverged ? A : null, diverged ? "zqx-cat-b" : null);
        if (diverged && state != CollectionAnnotation.InDivergence)
        {
            await stock.ResolveAsync(item, chosen: state == CollectionAnnotation.Resolved);
        }

        var before = await stock.FilteredAsync(state);
        await stock.EmptyAsync(item);

        Assert.Equal([item], before);
        Assert.Empty(await stock.FilteredAsync(state));
        Assert.Equal([CollectionAnnotation.Closed], await stock.StatesAsync());
        Assert.Equal([item], await stock.FilteredAsync(CollectionAnnotation.Closed));
    }
}
