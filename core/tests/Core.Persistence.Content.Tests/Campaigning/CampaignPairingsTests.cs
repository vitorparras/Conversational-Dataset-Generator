using Core.Persistence.Content;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>What two people read never comes alone: with it come the share declared, the items it is over and every category, also the ones the draw left out.</summary>
[Trait("Category", "Database")]
public sealed class CampaignPairingsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task ItemsReadTwiceComeWithTheShareDeclaredAndTheTotal()
    {
        await using var ready = await HalfPairedAsync();
        var campaign = (await ready.LatestAsync()).Id;
        var pairings = new CampaignPairings(ready.World.Content.DataSource);

        var before = Assert.IsType<CampaignPairing>(await pairings.OfAsync(1, campaign, Token));
        await AnnotateEverythingAsync(ready);
        var after = Assert.IsType<CampaignPairing>(await pairings.OfAsync(1, campaign, Token));

        Assert.Equal((50, 2, 2, 1, 0), (before.SharePercent, before.Items, before.Pairable, before.Drawn, before.ReadTwice));
        Assert.Equal((50, 2, 2, 1, 1), (after.SharePercent, after.Items, after.Pairable, after.Drawn, after.ReadTwice));
        Assert.Null(await pairings.OfAsync(2, campaign, Token));
    }

    [DatabaseFact]
    public async Task CategoryLeftOutOfTheDrawnItemsIsNamed()
    {
        await using var ready = await HalfPairedAsync();

        // The category of the item only one person has is in the campaign, and still left out of the drawn part.
        await AnnotateEverythingAsync(ready);

        var pairing = Assert.IsType<CampaignPairing>(await new CampaignPairings(ready.World.Content.DataSource).OfAsync(1, (await ready.LatestAsync()).Id, Token));
        Assert.Equal([new PairedCategory("zqx-cat-a", 1), new PairedCategory("zqx-cat-b", 0)], pairing.Categories);
    }

    /// <summary>A campaign open over two items, one of them drawn for both people.</summary>
    private static async Task<CampaignCase> HalfPairedAsync()
    {
        var ready = await CampaignCase.CreateAsync();
        Assert.Equal(CampaignOutcome.Done, (await ready.OpenAsync(ready.Declared with { PairPercent = 50 })).Outcome);
        return ready;
    }

    /// <summary>Everyone annotates what is theirs: the item of both with the first category, the other with the second.</summary>
    private static async Task AnnotateEverythingAsync(CampaignCase ready)
    {
        var work = new[] { (Person: ready.World.First, Items: await ready.World.MineAsync(ready.World.First)), (Person: ready.World.Second, Items: await ready.World.MineAsync(ready.World.Second)) };
        var given = work.SelectMany(share => share.Items.Split(',').Select(item => (share.Person, Item: long.Parse(item, System.Globalization.CultureInfo.InvariantCulture)))).ToLookup(one => one.Item, one => one.Person);
        foreach (var (person, item, category) in given.SelectMany(item => item.Select(person => (person, item.Key, item.Count() == 2 ? "zqx-cat-a" : "zqx-cat-b"))))
        {
            Assert.Equal(AnnotationOutcome.Recorded, (await CampaignCase.RecordAsync(ready.World, SeededAnnotations.Row(1, person, item, category))).Outcome);
        }
    }
}
