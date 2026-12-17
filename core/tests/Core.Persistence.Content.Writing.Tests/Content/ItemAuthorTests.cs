using Core.Persistence.Content;
using Core.Persistence.Content.Writing;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Content;

/// <summary>The author of an item is written by the marker its map holds for an author, and refused when the map holds none by that marker.</summary>
[Trait("Category", "Database")]
public sealed class ItemAuthorTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task AuthorIsWrittenWhenTheMapHoldsOtherPeopleToo()
    {
        await using var world = await ContentWorld.CreateAsync();
        var markers = PseudonymizedTexts.Draw(2);

        var item = await world.Writer.AddPseudonymizedItemAsync(1, SpokenBy(markers[1], Entry(markers[0], author: false), Entry(markers[1], author: true)), Token);

        Assert.Equal(markers[1], await world.OwnerInDomainAsync(1, "SELECT author_marker FROM content.item_text WHERE id = @id", ("id", item)));
    }

    [DatabaseFact]
    public async Task AuthorTheMapDoesNotHoldIsRefusedByTheItem()
    {
        await using var world = await ContentWorld.CreateAsync();
        var markers = PseudonymizedTexts.Draw(2);

        var refused = await Assert.ThrowsAsync<ArgumentException>(
            () => world.Writer.AddPseudonymizedItemAsync(1, SpokenBy(markers[1], Entry(markers[0], author: true)), Token));

        Assert.Equal("item", refused.ParamName);
        Assert.StartsWith("The author of the item is not a marker its map holds for an author.", refused.Message, StringComparison.Ordinal);
    }

    private static NewItemText SpokenBy(string author, params NewMapEntry[] map) =>
        PseudonymizedTexts.WithMap(map) with { Structure = new ItemStructure(0, AuthorMarker: author) };

    private static NewMapEntry Entry(string marker, bool author) => new(marker, PseudonymizedTexts.OriginalOf(marker), author, OccurrenceDestination.Pseudonymize);
}
