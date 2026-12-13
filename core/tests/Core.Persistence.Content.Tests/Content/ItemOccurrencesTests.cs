using Core.Persistence.Content;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Content.Reading;
using Core.Persistence.Content.Writing;
using Core.Persistence.Custody;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Keys;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// The destinations of the occurrences of an item are stored with it, sealed, in the statement that adds it, and a later stage reads the destination that was stored and decides nothing
/// (issue 84, CA-4); they never change but by the emptying of the item, which clears them.
/// </summary>
[Trait("Category", "Database")]
public sealed class ItemOccurrencesTests
{
    private const string Raw = "texto bruto sintetico zqx";
    private const string Protocol = "PROT-2026/0042";
    private const string Changed = "CE004";
    private const string Events =
        "SELECT coalesce(string_agg(item_kind || ',' || item_id || ',' || step || ',' || reason || ',' || coalesce(actor_person_id::text, 'system'), ';' ORDER BY sequence), '') "
        + "FROM public.custody_event";

    private static readonly ItemOccurrence[] Decided =
    [
        new(0, 6, "PERSON", OccurrenceDestination.Pseudonymize),
        new(10, 16, "LOCATION", OccurrenceDestination.Preserve),
        new(20, 28, "PERSON", OccurrenceDestination.Remove),
    ];

    [DatabaseFact]
    public async Task TheDestinationStoredIsTheOneAStageAfterReads()
    {
        await using var world = await ContentWorld.CreateAsync();
        var item = await world.Writer.AddItemTextAsync(1, new NewItemText(Raw, null, Decided), TestContext.Current.CancellationToken);

        var read = await new ItemOccurrenceReader(world.Reader).ReadAsync(ContentActor.Of(SystemWork.GuaranteeCheck), 1, item, TestContext.Current.CancellationToken);

        Assert.Equal(ContentReadOutcome.Read, read.Reading.Outcome);
        Assert.Equal(Decided, read.Occurrences);
    }

    [DatabaseFact]
    public async Task TheReadingIsAnEventOfTheChainAboutTheItemAndNeverCarriesWhatWasRead()
    {
        await using var world = await ContentWorld.CreateAsync();
        var item = await world.Writer.AddItemTextAsync(1, new NewItemText(Raw, null, Decided), TestContext.Current.CancellationToken);

        _ = await new ItemOccurrenceReader(world.Reader).ReadAsync(ContentActor.Of(SystemWork.GuaranteeCheck), 1, item, TestContext.Current.CancellationToken);

        Assert.Equal($"item_text,{item},occurrences_read,content_read,system", await world.ScalarAsync(Events));
    }

    [DatabaseFact]
    public async Task ATextAnalysedWithNothingFoundIsStoredAsDecidedWithNoOccurrences()
    {
        await using var world = await ContentWorld.CreateAsync();
        var item = await world.Writer.AddItemTextAsync(1, new NewItemText(Raw, null, []), TestContext.Current.CancellationToken);

        var read = await new ItemOccurrenceReader(world.Reader).ReadAsync(ContentActor.Of(SystemWork.GuaranteeCheck), 1, item, TestContext.Current.CancellationToken);

        Assert.Equal(ContentReadOutcome.Read, read.Reading.Outcome);
        Assert.Equal(0, read.Occurrences?.Count);
    }

    [DatabaseFact]
    public async Task AnItemWithoutTheDecisionIsADefectOfTheCallerAndIsNeverAdded()
    {
        await using var world = await ContentWorld.CreateAsync();

        var defect = await Assert.ThrowsAsync<ArgumentNullException>(
            () => world.Writer.AddItemTextAsync(1, new NewItemText(Raw, null, (IReadOnlyList<ItemOccurrence>)null!), TestContext.Current.CancellationToken));

        Assert.Equal(("occurrences", 0L), (defect.ParamName, await world.ScalarAsync("SELECT count(*) FROM content.item_text")));
    }

    [DatabaseTheory]
    [InlineData("UPDATE content.item_text SET occurrences = '\\x01' WHERE id = @id")]
    [InlineData("UPDATE content.item_text SET occurrences = NULL WHERE id = @id")]
    public async Task TheOccurrencesOfAnItemNotEmptiedNeverChangeWhoeverWrites(string change)
    {
        await using var world = await ContentWorld.CreateAsync();
        var item = await world.Writer.AddItemTextAsync(1, new NewItemText(Raw, null, Decided), TestContext.Current.CancellationToken);

        var byApplication = await Assert.ThrowsAsync<PostgresException>(() => world.InDomainAsync(1, change, ("id", item)));
        var byOwner = await Assert.ThrowsAsync<PostgresException>(() => world.OwnerInDomainAsync(1, change, ("id", item)));

        Assert.Equal((Changed, Changed), (byApplication.SqlState, byOwner.SqlState));
    }

    [DatabaseFact]
    public async Task EmptyingTheItemClearsTheOccurrencesAndTheyAreReadAsEmptied()
    {
        await using var world = await ContentWorld.CreateAsync();
        var item = await world.Writer.AddItemTextAsync(1, new NewItemText(Raw, null, Decided), TestContext.Current.CancellationToken);
        var curator = await world.PersonAsync("zqx-curator");

        _ = await world.Emptier.EmptyAsync(
            new ItemEmptying(ContentActor.Person(curator), 1, item, EmptyingMotive.RemovalRequestedBySubject, Protocol),
            TestContext.Current.CancellationToken);
        var read = await new ItemOccurrenceReader(world.Reader).ReadAsync(ContentActor.Of(SystemWork.GuaranteeCheck), 1, item, TestContext.Current.CancellationToken);

        Assert.Equal(ContentReadOutcome.Emptied, read.Reading.Outcome);
        Assert.Null(read.Occurrences);
        Assert.Equal(0L, await world.OwnerInDomainAsync(1, "SELECT count(*) FROM content.item_text WHERE occurrences IS NOT NULL"));
    }

    [DatabaseFact]
    public async Task TheOccurrencesAreStoredSealedAndNeverWithTheKindOrTheDestinationInClear()
    {
        await using var world = await ContentWorld.CreateAsync();
        var item = await world.Writer.AddItemTextAsync(1, new NewItemText(Raw, null, Decided), TestContext.Current.CancellationToken);

        var stored = await world.StoredAsync(1, "SELECT occurrences FROM content.item_text WHERE id = @id", item);

        var shown = System.Text.Encoding.UTF8.GetString(stored);
        Assert.Equal([false, false], [shown.Contains("PERSON", StringComparison.Ordinal), shown.Contains("Pseudonymize", StringComparison.Ordinal)]);
    }

    [Fact]
    public void AReaderOverNoReaderOfProtectedContentIsRefused() =>
        Assert.Equal("reader", Assert.Throws<ArgumentNullException>(() => new ItemOccurrenceReader(null!)).ParamName);

    [Fact]
    public async Task AReadingWithNoAuthorIsRefusedBeforeAnythingIsRead()
    {
        await using var dataSource = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Username=u;Password=p;Database=d");
        var reader = new ItemOccurrenceReader(new ProtectedContentReader(dataSource, null!, null!));

        var defect = await Assert.ThrowsAsync<ArgumentNullException>(() => reader.ReadAsync(null!, 1, 1, TestContext.Current.CancellationToken));

        Assert.Equal("author", defect.ParamName);
    }

    [DatabaseFact]
    public async Task OccurrencesAreSealedWithTheRawPurpose()
    {
        await using var world = await ContentWorld.CreateAsync();
        var item = await world.Writer.AddItemTextAsync(1, new NewItemText(Raw, null, Decided), TestContext.Current.CancellationToken);

        var occurrences = await world.StoredAsync(1, "SELECT occurrences FROM content.item_text WHERE id = @id", item);
        var raw = await world.StoredAsync(1, "SELECT raw_text FROM content.item_text WHERE id = @id", item);

        Assert.StartsWith("texto-bruto/1/", EnvelopeCipher.LabelOf(occurrences), StringComparison.Ordinal);
        Assert.Equal(EnvelopeCipher.LabelOf(raw), EnvelopeCipher.LabelOf(occurrences));
    }

    [DatabaseFact]
    public async Task DestinationCountsMatchTheDecidedOccurrences()
    {
        await using var world = await ContentWorld.CreateAsync();
        var item = await world.Writer.AddItemTextAsync(1, new NewItemText(Raw, null, [.. Decided, Decided[0]]), TestContext.Current.CancellationToken);

        var counted = await world.OwnerInDomainAsync(
            1, "SELECT removed_passages || ',' || pseudonymized_passages || ',' || preserved_passages FROM content.item_text WHERE id = @id", ("id", item));

        Assert.Equal("1,2,1", counted);
    }
}
