using Core.Persistence.Content;
using Core.Persistence.Content.Writing;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Content;

/// <summary>What the row of an item keeps beside its texts: the occurrences only when they were decided, how many went to each destination, and where the item stands in its material.</summary>
[Trait("Category", "Database")]
public sealed class ItemTextStorageTests
{
    private const string Raw = "texto bruto sintetico zqx";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task OccurrencesAreStoredOnlyForAnItemWhoseOccurrencesWereDecided()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await world.Writer.AddItemTextAsync(1, new NewItemText(Raw), Token);
        _ = await world.Writer.AddItemTextAsync(1, new NewItemText(Raw, null, []), Token);

        var absent = await world.OwnerInDomainAsync(1, "SELECT string_agg((occurrences IS NULL)::text, ',' ORDER BY id) FROM content.item_text");

        Assert.Equal("true,false", absent);
    }

    [DatabaseFact]
    public async Task EachDestinationIsCountedByTheOccurrencesDecidedForIt()
    {
        await using var world = await ContentWorld.CreateAsync();
        ItemOccurrence[] decided =
        [
            new(0, 2, "PERSON", OccurrenceDestination.Remove),
            new(3, 5, "PERSON", OccurrenceDestination.Pseudonymize),
            new(6, 8, "PERSON", OccurrenceDestination.Pseudonymize),
            new(9, 11, "LOCATION", OccurrenceDestination.Preserve),
            new(12, 14, "LOCATION", OccurrenceDestination.Preserve),
            new(15, 17, "LOCATION", OccurrenceDestination.Preserve),
        ];

        var item = await world.Writer.AddItemTextAsync(1, new NewItemText(Raw, null, decided), Token);

        var counted = await world.OwnerInDomainAsync(
            1, "SELECT removed_passages || ',' || pseudonymized_passages || ',' || preserved_passages FROM content.item_text WHERE id = @id", ("id", item));
        Assert.Equal("1,2,3", counted);
    }

    [DatabaseFact]
    public async Task ThePositionOfTheItemInItsMaterialIsStored()
    {
        await using var world = await ContentWorld.CreateAsync();

        var item = await world.Writer.AddItemTextAsync(1, ItemTexts.Of(Raw) with { Structure = new ItemStructure(3) }, Token);

        Assert.Equal(3, await world.OwnerInDomainAsync(1, "SELECT position FROM content.item_text WHERE id = @id", ("id", item)));
    }

    [Fact]
    public void AnItemSaidToBeDecidedWithoutItsOccurrencesIsRefused()
    {
        IReadOnlyList<ItemOccurrence>? none = null;

        var refused = Assert.Throws<ArgumentNullException>(() => new NewItemText(Raw, null, none!));

        Assert.Equal("occurrences", refused.ParamName);
    }
}
