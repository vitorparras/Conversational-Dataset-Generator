using System.Globalization;
using Core.Persistence.Content;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Content.Reading;
using Core.Persistence.Content.Writing;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Content;

/// <summary>What each part of a material says of itself: the form its batch declared, its author by the marker, and, in a block, why it holds no text to open.</summary>
[Trait("Category", "Database")]
public sealed class MaterialPartsTests
{
    private const string ReadItems = "SELECT string_agg(item_id::text, ',' ORDER BY sequence) FROM public.custody_event WHERE step = 'pseudonymized_text_read'";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task PartSaysTheFormItsBatchDeclared()
    {
        await using var world = await ContentWorld.CreateAsync();
        await world.Database.RunAsOwnerAsync(SeededBatches.StatementsOfForm(1, "document"));
        var batch = (long)(await world.OwnerInDomainAsync(1, "SELECT max(id) FROM content.ingestion_batch"))!;
        var item = Assert.NotNull((await world.Writer.Inner.AddPseudonymizedItemAsync(1, batch, Placed(0), Token)).ItemId);

        var outline = await new MaterialOutlineReader(world.DataSource).ReadAsync(world.Actor, 1, item, Token);

        Assert.Equal((item, "document"), Assert.Single((outline?.Parts ?? []).Select(part => (part.ItemId, part.Form))));
    }

    [DatabaseFact]
    public async Task PartOfABlockWithoutATextToOpenSaysWhyAndIsNotRecorded()
    {
        await using var world = await ContentWorld.CreateAsync();
        var open = await world.Writer.AddPseudonymizedItemAsync(1, Placed(0), Token);
        var emptied = await world.Writer.AddPseudonymizedItemAsync(1, Placed(1), Token);
        var withheld = await world.Writer.AddPseudonymizedItemAsync(1, Placed(2), Token);
        var clearedWithoutText = await world.Writer.AddItemTextAsync(1, ItemTexts.Of("bruto zqx", "sanitizado zqx"), Token);
        var rawAlone = await world.Writer.AddItemTextAsync(1, ItemTexts.Of("bruto zqx"), Token);
        var emptying = new ItemEmptying(ContentActor.Person(await world.PersonAsync("zqx-curator")), 1, emptied, EmptyingMotive.ContractRequirement, "PROT-2026/0042");
        Assert.Equal(EmptyingOutcome.Emptied, (await world.Emptier.EmptyAsync(emptying, Token)).Outcome);
        Assert.Equal(1, await world.AsSuperuserAsync("DELETE FROM content.item_cleared WHERE item_id = @id", ("id", withheld)));

        var block = await new MaterialReader(world.DataSource, world.Content).OpenAsync(world.Actor, 1, [open, emptied, withheld, clearedWithoutText, rawAlone], Token);

        Assert.Equal(
            new (long?, ContentReadOutcome, string?)[]
            {
                (open, ContentReadOutcome.Read, "zqx 0"),
                (emptied, ContentReadOutcome.Emptied, null),
                (withheld, ContentReadOutcome.Withheld, null),
                (clearedWithoutText, ContentReadOutcome.Empty, null),
                (rawAlone, ContentReadOutcome.Empty, null),
            },
            block.Items.Select(read => (read.RowId, read.Outcome, read.Text)));
        Assert.Equal(open.ToString(CultureInfo.InvariantCulture), await world.ScalarAsync(ReadItems));
    }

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

    private static NewItemText Placed(int position) =>
        ItemTexts.PseudonymizedItem("bruto zqx", "sanitizado zqx", $"zqx {position}") with { Structure = new ItemStructure(position) };

    private static NewItemText SpokenBy(string author, params NewMapEntry[] map) =>
        PseudonymizedTexts.WithMap(map) with { Structure = new ItemStructure(0, AuthorMarker: author) };

    private static NewMapEntry Entry(string marker, bool author) => new(marker, PseudonymizedTexts.OriginalOf(marker), author, OccurrenceDestination.Pseudonymize);
}
