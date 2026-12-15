using Core.Persistence.Content;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Content.Glossary;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Ingestion;
using Core.Persistence.Tests.Reversal;

namespace Core.Persistence.Tests.Glossary;

/// <summary>
/// The example of an entry is looked for, whole, in the original and the pseudonymized text of every accepted item of the domain before the entry is written: found, or not looked for in an item
/// that does not open, the entry is refused; an emptied item or a text that does not exist refuses nothing; each reading is an event of the system.
/// </summary>
[Trait("Category", "Database")]
public sealed class GlossaryExampleCheckTests
{
    private const long Curator = 3;
    private const string Raw = "antes o  Exemplo\nzqx inteiro depois";
    private const string Pseudonymized = "outro texto zqx";
    private const string Count = "SELECT count(*) FROM content.glossary_entry";
    private const string Readings = "SELECT string_agg(concat_ws(':', item_id, step, actor_system, actor_person_id), ',' ORDER BY sequence) FROM public.custody_event WHERE step LIKE '%text_read'";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseTheory]
    [InlineData("Exemplo\nzqx inteiro")]
    [InlineData("  exemplo ZQX   inteiro ")]
    [InlineData("outro texto")]
    public async Task ExampleFoundInEitherTextIsRefusedWhateverItsCaseAndSpacing(string example)
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await ItemAsync(world, 1);

        var refused = await RecordAsync(world, example);

        Assert.Equal((new GlossaryRecording(GlossaryOutcome.ExampleInTheMaterial), 0L), (refused, await world.InDomainAsync(1, Count)));
    }

    [DatabaseFact]
    public async Task ExampleInTheLastItemIsFound()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await ItemAsync(world, 1);
        _ = await world.Writer.AddItemTextAsync(1, ItemTexts.Of("somente aqui zqx"), Token);

        Assert.Equal(GlossaryOutcome.ExampleInTheMaterial, (await RecordAsync(world, "somente aqui")).Outcome);
    }

    [DatabaseFact]
    public async Task ItemIsLookedInOnceItsBatchIsAccepted()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await IngestionWorld.OpenAsync(world);
        _ = await IngestionWorld.AddPseudonymizedItemAsync(world, batch, ItemTexts.PseudonymizedItem(Raw, "texto sanitizado zqx", Pseudonymized));

        var inReview = await RecordAsync(world, "Exemplo zqx inteiro");
        var accepted = await IngestionWorld.AcceptAsync(world, batch);
        var afterwards = await RecordAsync(world, "Exemplo zqx inteiro");

        Assert.Equal(
            (GlossaryOutcome.Recorded, BatchOutcome.Accepted, GlossaryOutcome.ExampleInTheMaterial), (inReview.Outcome, accepted.Outcome, afterwards.Outcome));
    }

    [DatabaseTheory]
    [InlineData("Exemplo zqx outro")]
    [InlineData("texto sanitizado")]
    public async Task ExampleThatOccursOnlyInPartOrOutsideTheTwoTextsIsRecorded(string example)
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await ItemAsync(world, 1);

        Assert.Equal(new GlossaryRecording(GlossaryOutcome.Recorded), await RecordAsync(world, example));
    }

    [DatabaseFact]
    public async Task EachReadingOfTheCheckIsAnEventOfTheSystem()
    {
        await using var world = await ContentWorld.CreateAsync();
        var both = await ItemAsync(world, 1);
        var onlyRaw = await world.Writer.AddItemTextAsync(1, ItemTexts.Of("texto bruto zqx"), Token);
        _ = await ItemAsync(world, 2);

        _ = await RecordAsync(world, "ausente zqx");

        Assert.Equal($"{both}:raw_text_read:t,{both}:pseudonymized_text_read:t,{onlyRaw}:raw_text_read:t", await world.ScalarAsync(Readings));
    }

    [DatabaseFact]
    public async Task WhoDoesNotCurateHasNothingOfTheMaterialRead()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await ItemAsync(world, 1);

        var refused = await world.Glossary.RecordAsync(1, await world.PersonAsync("zqx-active"), new GlossaryDraft("t", "s", "c", "Exemplo zqx"), Token);

        Assert.Equal((GlossaryOutcome.NotCuration, (object?)DBNull.Value), (refused.Outcome, await world.ScalarAsync(Readings) ?? DBNull.Value));
    }

    [DatabaseFact]
    public async Task EmptiedItemAndTextThatDoesNotExistAreNotFailures()
    {
        await using var world = await ContentWorld.CreateAsync();
        var item = await ItemAsync(world, 1);
        _ = await world.Writer.AddItemTextAsync(1, ItemTexts.Of("texto bruto zqx"), Token);
        var emptied = await world.Emptier.EmptyAsync(new ItemEmptying(ContentActor.Person(Curator), 1, item, EmptyingMotive.ContractRequirement, "zqx-1"), Token);
        Assert.Equal(EmptyingOutcome.Emptied, emptied.Outcome);

        Assert.Equal(new GlossaryRecording(GlossaryOutcome.Recorded), await RecordAsync(world, "Exemplo zqx inteiro"));
    }

    [DatabaseFact]
    public async Task ItemsThatDoNotOpenRefuseTheEntryAndAreCountedOnceEach()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await ItemAsync(world, 1);
        _ = await ItemAsync(world, 1);
        using var without = SyntheticCustody.Holding(["mapa-reversao/1/v1"]);

        var refused = await new GlossaryEntries(world.DataSource, without.Content).RecordAsync(1, Curator, new GlossaryDraft("t", "s", "c", "ausente zqx"), Token);

        Assert.Equal((new GlossaryRecording(GlossaryOutcome.MaterialNotOpened, 2), 0L), (refused, await world.InDomainAsync(1, Count)));
    }

    [DatabaseFact]
    public async Task ItemWhoseTextIsCorruptedIsCountedAndDoesNotStopTheCheck()
    {
        await using var world = await ContentWorld.CreateAsync();
        var corrupted = await ItemAsync(world, 1);
        await CorruptAsync(world, corrupted);

        var refused = await RecordAsync(world, "ausente zqx");
        _ = await world.Writer.AddItemTextAsync(1, ItemTexts.Of("somente aqui zqx"), Token);
        var found = await RecordAsync(world, "somente aqui");

        Assert.Equal(new GlossaryRecording(GlossaryOutcome.MaterialNotOpened, 1), refused);
        Assert.Equal(new GlossaryRecording(GlossaryOutcome.ExampleInTheMaterial), found);
    }

    [DatabaseTheory]
    [InlineData("raw_text_read", 1)]
    [InlineData("raw_text_read", 2)]
    [InlineData("pseudonymized_text_read", 2)]
    public async Task ConflictWithAnotherWriterOfTheChainIsTriedAgain(string step, int conflicts)
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await ItemAsync(world, 1);
        await ReversalReveals.RefuseTheFirstInTheChainAsync(world, step, conflicts, "40001");

        var recorded = await RecordAsync(world, "ausente zqx");

        Assert.Equal((new GlossaryRecording(GlossaryOutcome.Recorded), conflicts + 1L), (recorded, await world.ScalarAsync(ReversalReveals.AttemptsInTheChain)));
    }

    [DatabaseFact]
    public async Task ConflictThatDoesNotPassCountsTheItemAfterThreeAttempts()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await ItemAsync(world, 1);
        await ReversalReveals.RefuseTheFirstInTheChainAsync(world, "raw_text_read", 99, "40001");

        var refused = await RecordAsync(world, "ausente zqx");

        Assert.Equal((new GlossaryRecording(GlossaryOutcome.MaterialNotOpened, 1), 3L), (refused, await world.ScalarAsync(ReversalReveals.AttemptsInTheChain)));
    }

    [DatabaseFact]
    public async Task WithheldTextIsCountedAsNotOpened()
    {
        await using var world = await ContentWorld.CreateAsync();
        var withheld = await ItemAsync(world, 1);
        Assert.Equal(1, await world.AsSuperuserAsync("DELETE FROM content.item_cleared WHERE item_id = @id", ("id", withheld)));

        Assert.Equal(new GlossaryRecording(GlossaryOutcome.MaterialNotOpened, 1), await RecordAsync(world, "outro texto"));
    }

    // The last byte of the raw text is changed outside the application, so the envelope has its label and no longer opens.
    private static Task CorruptAsync(ContentWorld world, long item) =>
        world.Database.ExecuteAsSuperuserAsync(
            "ALTER TABLE content.item_text DISABLE TRIGGER USER; "
            + "UPDATE content.item_text SET raw_text = set_byte(raw_text, length(raw_text) - 1, get_byte(raw_text, length(raw_text) - 1) # 1) WHERE id = @id; "
            + "ALTER TABLE content.item_text ENABLE TRIGGER USER",
            ("id", item));

    private static Task<long> ItemAsync(ContentWorld world, int domainId) =>
        world.Writer.AddPseudonymizedItemAsync(domainId, ItemTexts.PseudonymizedItem(Raw, "texto sanitizado zqx", Pseudonymized), Token);

    private static Task<GlossaryRecording> RecordAsync(ContentWorld world, string example) =>
        world.Glossary.RecordAsync(1, Curator, new GlossaryDraft("zqx-termo", "zqx-sentido", "zqx-contexto", example), Token);
}
