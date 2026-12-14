using Core.Persistence.Content;
using Core.Persistence.Content.Reading;
using Core.Persistence.Content.Writing;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// The structure of an item and the reading of its material by blocks (issue 126): the structure is written with the item, the author as the marker of the map and never the name, and
/// never changes; an item written without it says so instead of inventing an order; a block opens all or nothing, one recorded reading for each item, and none when the chain refuses one.
/// </summary>
[Trait("Category", "Database")]
public sealed class MaterialReaderTests
{
    private const string Raw = "texto bruto sintetico zqx";
    private const string Sanitized = "texto sanitizado sintetico zqx";
    private const string AuthorName = "zqx-nome-sintetico-do-autor";
    private const string Readings = "SELECT count(*) FROM public.custody_event WHERE step = 'pseudonymized_text_read'";
    private const string ChainRefusesTheSecond =
        "CREATE FUNCTION public.zqx_chain_refuses() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $f$ "
        + "BEGIN RAISE EXCEPTION 'broken' USING ERRCODE = 'CE002'; END $f$; "
        + "CREATE TRIGGER zqx_chain_refuses BEFORE INSERT ON public.custody_event FOR EACH ROW WHEN (NEW.step = 'pseudonymized_text_read' AND NEW.item_id = %ID%) "
        + "EXECUTE FUNCTION public.zqx_chain_refuses()";

    private static readonly DateTimeOffset Said = new(2031, 3, 4, 8, 1, 0, TimeSpan.FromHours(-3));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task StructureIsRecordedWithTheMarkerNeverTheName()
    {
        await using var world = await ContentWorld.CreateAsync();
        var author = ItemTexts.Marker();
        var structure = new ItemStructure(2, 0, Said, author);

        var item = await world.Writer.AddPseudonymizedItemAsync(1, Spoken(author, $"zqx {author} zqx") with { Structure = structure }, Token);
        var outline = await Outlines(world).ReadAsync(world.Actor, 1, item, Token);

        Assert.Equal(structure, Assert.Single(outline?.Parts ?? []).Structure);
        Assert.Equal(author, await world.OwnerInDomainAsync(1, "SELECT author_marker FROM content.item_text WHERE id = @id", ("id", item)));
        Assert.Equal(
            (false, false),
            ((bool)(await world.OwnerInDomainAsync(1, "SELECT strpos(to_jsonb(l)::text, @name) > 0 FROM content.item_listing l WHERE item_id = @id", ("id", item), ("name", AuthorName)))!,
             (bool)(await world.OwnerInDomainAsync(
                 1, "SELECT strpos(concat_ws(';', position, replies_to, said_at, author_marker), @name) > 0 FROM content.item_text WHERE id = @id", ("id", item), ("name", AuthorName)))!));
    }

    [DatabaseFact]
    public async Task NameInPlaceOfTheMarkerIsRefusedAndNothingIsWritten()
    {
        await using var world = await ContentWorld.CreateAsync();
        var author = ItemTexts.Marker();

        _ = await Assert.ThrowsAsync<ArgumentException>(
            () => world.Writer.AddPseudonymizedItemAsync(1, Spoken(author, "zqx") with { Structure = new ItemStructure(0, AuthorMarker: AuthorName) }, Token));
        var notAnAuthor = ItemTexts.Of(Raw, Sanitized, "zqx") with
        {
            Map = [new NewMapEntry(author, AuthorName, false, OccurrenceDestination.Pseudonymize)],
            Structure = new ItemStructure(0, AuthorMarker: author),
        };
        _ = await Assert.ThrowsAsync<ArgumentException>(() => world.Writer.AddPseudonymizedItemAsync(1, notAnAuthor, Token));

        Assert.Equal(0L, await world.ScalarAsync("SELECT count(*) FROM content.item_text"));
    }

    [DatabaseFact]
    public async Task ItemIngestedBeforeSaysStructureWasNotDeclared()
    {
        await using var world = await ContentWorld.CreateAsync();
        var first = await world.Writer.AddPseudonymizedItemAsync(1, ItemTexts.PseudonymizedItem(Raw, Sanitized, "zqx um"), Token);
        var second = await world.Writer.AddPseudonymizedItemAsync(1, ItemTexts.PseudonymizedItem(Raw, Sanitized, "zqx dois"), Token);

        var outline = await Outlines(world).ReadAsync(world.Actor, 1, second, Token);

        Assert.Equal(new (long, ItemStructure?)[] { (first, null), (second, null) }, outline?.Parts.Select(part => (part.ItemId, part.Structure)));
    }

    [DatabaseFact]
    public async Task OutlineFollowsThePositionsAndNotTheEntrance()
    {
        await using var world = await ContentWorld.CreateAsync();
        var later = await world.Writer.AddPseudonymizedItemAsync(1, Placed(1), Token);
        var earlier = await world.Writer.AddPseudonymizedItemAsync(1, Placed(0), Token);

        var outline = await Outlines(world).ReadAsync(world.Actor, 1, later, Token);

        Assert.Equal(new[] { earlier, later }, outline?.Parts.Select(part => part.ItemId));
    }

    [DatabaseFact]
    public async Task ItemOfAnotherDomainHasNoOutlineAndOpensNothing()
    {
        await using var world = await ContentWorld.CreateAsync();
        var elsewhere = await world.Writer.AddPseudonymizedItemAsync(2, Placed(0), Token);

        var outline = await Outlines(world).ReadAsync(world.Actor, 1, elsewhere, Token);
        var block = await Reader(world).OpenAsync(world.Actor, 1, [elsewhere], Token);

        Assert.Equal((null, ContentReadOutcome.NotFound, 0L), (outline, block.Outcome, await world.ScalarAsync(Readings)));
    }

    [DatabaseFact]
    public async Task StructureNeverChangesAfterTheInsert()
    {
        await using var world = await ContentWorld.CreateAsync();
        var item = await world.Writer.AddPseudonymizedItemAsync(1, Placed(3), Token);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.AsSuperuserAsync("UPDATE content.item_text SET position = 0 WHERE id = @id", ("id", item)));

        Assert.Equal("CE006", refused.SqlState);
    }

    [DatabaseFact]
    public async Task BlockOpensEachItemWithOneRecordedReadingEach()
    {
        await using var world = await ContentWorld.CreateAsync();
        var items = await ThreeAsync(world);

        var block = await Reader(world).OpenAsync(world.Actor, 1, items, Token);

        Assert.Equal(
            (ContentReadOutcome.Read, new[] { "zqx 0", "zqx 1", "zqx 2" }, 3L),
            (block.Outcome, block.Items.Select(read => read.Text).ToArray(), await world.ScalarAsync(Readings)));
    }

    [DatabaseFact]
    public async Task BlockOpensAllOrNothingWhenTheChainRefuses()
    {
        await using var world = await ContentWorld.CreateAsync();
        var items = await ThreeAsync(world);
        _ = await world.AsSuperuserAsync(ChainRefusesTheSecond.Replace("%ID%", items[1].ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal));

        var block = await Reader(world).OpenAsync(world.Actor, 1, items, Token);

        Assert.Equal((ContentReadOutcome.NotRecorded, 0, 0L), (block.Outcome, block.Items.Count, await world.ScalarAsync(Readings)));
        Assert.NotNull(block.Refusal);
    }

    [DatabaseFact]
    public async Task BlockWithoutAGrantInForceOpensNothing()
    {
        await using var world = await ContentWorld.CreateAsync();
        var items = await ThreeAsync(world);
        _ = await world.ScalarAsync("UPDATE public.domain_grant SET revoked_at = now() WHERE person_id = @person", ("person", world.Actor.Author.PersonId!.Value));

        var block = await Reader(world).OpenAsync(world.Actor, 1, items, Token);

        Assert.Equal((ContentReadOutcome.WithoutGrant, 0, 0L), (block.Outcome, block.Items.Count, await world.ScalarAsync(Readings)));
    }

    private static MaterialReader Reader(ContentWorld world) => new(world.DataSource, world.Content);

    private static MaterialOutlineReader Outlines(ContentWorld world) => new(world.DataSource);

    private static NewItemText Spoken(string author, string pseudonymized) =>
        ItemTexts.Of(Raw, Sanitized, pseudonymized) with { Map = [new NewMapEntry(author, AuthorName, true, OccurrenceDestination.Pseudonymize)] };

    private static NewItemText Placed(int position) => ItemTexts.PseudonymizedItem(Raw, Sanitized, $"zqx {position}") with { Structure = new ItemStructure(position) };

    private static async Task<long[]> ThreeAsync(ContentWorld world) =>
        [
            await world.Writer.AddPseudonymizedItemAsync(1, Placed(0), Token),
            await world.Writer.AddPseudonymizedItemAsync(1, Placed(1), Token),
            await world.Writer.AddPseudonymizedItemAsync(1, Placed(2), Token),
        ];
}
