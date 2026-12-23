using Core.Persistence.Content;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Content.Glossary;
using Core.Persistence.Content.Reading;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Ingestion;
using Core.Persistence.Tests.Reversal;
using Npgsql;

namespace Core.Persistence.Tests.Glossary;

/// <summary>
/// The example of an entry is looked for, whole, in the original and the pseudonymized text of every item of the domain, of a batch under review too, before the entry is written: found, or not looked for in an item
/// that does not open, the entry is refused; an emptied item or a text that does not exist refuses nothing; each reading is an event of the system, and the example found is an event of who asked.
/// </summary>
[Trait("Category", "Database")]
public sealed class GlossaryExampleCheckTests
{
    private const long Curator = 3;
    private const string Raw = "antes o  Exemplo\nzqx inteiro depois";
    private const string Pseudonymized = "outro texto zqx";
    private const string Count = "SELECT count(*) FROM content.glossary_entry";
    private const string Readings = "SELECT string_agg(concat_ws(':', item_id, step, actor_system, actor_person_id), ',' ORDER BY sequence) FROM public.custody_event WHERE step LIKE '%text_read'";

    private const string Writings = "SELECT count(DISTINCT xmin::text) FROM public.custody_event WHERE step LIKE '%text_read'";

    private const string Refusals =
        "SELECT string_agg(concat_ws(':', item_kind, item_id, step, reason, actor_system, actor_person_id, reference), ',') FROM public.custody_event WHERE step = 'glossary_example_refused'";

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
    public async Task ExampleIsFoundWhicheverWayItsAccentIsWritten()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await world.Writer.AddItemTextAsync(1, ItemTexts.Of("a raza\u0303o zqx, a ação zqx"), Token);

        var composed = await RecordAsync(world, "razão zqx");
        var apart = await RecordAsync(world, "ac\u0327a\u0303o zqx");

        Assert.Equal((GlossaryOutcome.ExampleInTheMaterial, GlossaryOutcome.ExampleInTheMaterial), (composed.Outcome, apart.Outcome));
    }

    [DatabaseFact]
    public async Task ExampleFoundLeavesInTheChainWhoAskedInWhichDomainAndWhenAndNothingElse()
    {
        await using var world = await ContentWorld.CreateAsync();
        var start = await world.ScalarAsync("SELECT clock_timestamp()");
        _ = await ItemAsync(world, 1);

        _ = await RecordAsync(world, "Exemplo zqx inteiro");

        Assert.Equal($"domain:1:glossary_example_refused:administrative_act:f:{Curator}", await world.ScalarAsync(Refusals));
        Assert.True((bool)(await world.ScalarAsync("SELECT occurred_at BETWEEN @start AND clock_timestamp() FROM public.custody_event WHERE step = 'glossary_example_refused'", ("start", start!)))!);
        Assert.Equal(0L, await world.ScalarAsync("SELECT count(*) FROM public.custody_event e WHERE e::text ~* 'zqx-(termo|sentido|contexto)|exemplo zqx'"));
    }

    [DatabaseTheory]
    [InlineData("3, false, 'person'", "glossary_example_refused")]
    [InlineData("NULL, true, 'domain'", "glossary_example_refused")]
    [InlineData("3, false, 'person'", "free_text_confirmed")]
    [InlineData("NULL, true, 'domain'", "free_text_confirmed")]
    public async Task DatabaseTakesTheRefusalAndTheConfirmationOnlyOfAPersonAboutADomain(string actorAndKind, string step)
    {
        await using var world = await ContentWorld.CreateAsync();

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.AsSuperuserAsync(
            $"INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason) VALUES ({actorAndKind}, 1, '{step}', 'administrative_act')"));

        Assert.Equal("custody_event_glossary_shape", refused.ConstraintName);
    }

    [DatabaseFact]
    public async Task EntryRecordedOrNotFullyCheckedLeavesNoRefusalOfTheExample()
    {
        await using var world = await ContentWorld.CreateAsync();
        var item = await ItemAsync(world, 1);

        var recorded = await RecordAsync(world, "ausente zqx");
        await CorruptAsync(world, item);
        var closed = await RecordAsync(world, "ausente zqx");

        Assert.Equal((GlossaryOutcome.Recorded, GlossaryOutcome.MaterialNotOpened), (recorded.Outcome, closed.Outcome));
        Assert.Equal((object)DBNull.Value, await world.ScalarAsync(Refusals) ?? DBNull.Value);
    }

    [DatabaseFact]
    public async Task RefusalThatMeetsAnotherWriterOfTheChainIsRecordedOnce()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await ItemAsync(world, 1);
        await ReversalReveals.RefuseTheFirstInTheChainAsync(world, "glossary_example_refused", 2, "40001");

        Assert.Equal(GlossaryOutcome.ExampleInTheMaterial, (await RecordAsync(world, "outro texto")).Outcome);

        Assert.Equal($"domain:1:glossary_example_refused:administrative_act:f:{Curator}", await world.ScalarAsync(Refusals));
    }

    [DatabaseFact]
    public async Task ExampleIsNotSaidToBeInTheMaterialWhenTheChainDoesNotTakeTheRefusal()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await ItemAsync(world, 1);
        await ReversalReveals.RefuseTheFirstInTheChainAsync(world, "glossary_example_refused", 99, "40001");

        var refused = await Assert.ThrowsAsync<CustodyChainBrokenException>(() => RecordAsync(world, "outro texto"));

        Assert.Equal("A recusa do exemplo não entrou na cadeia de custódia; nada foi gravado.", refused.Message);
        Assert.Equal((0L, 10L), (await world.InDomainAsync(1, Count), await world.ScalarAsync(ReversalReveals.AttemptsInTheChain)));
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
    public async Task ExampleInABatchUnderReviewIsRefused()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await IngestionWorld.OpenAsync(world);
        _ = await IngestionWorld.AddPseudonymizedItemAsync(world, batch, ItemTexts.PseudonymizedItem(Raw, "texto sanitizado zqx", Pseudonymized));

        var raw = await RecordAsync(world, "Exemplo zqx inteiro");
        var pseudonymized = await RecordAsync(world, "outro texto");

        Assert.Equal((GlossaryOutcome.ExampleInTheMaterial, GlossaryOutcome.ExampleInTheMaterial), (raw.Outcome, pseudonymized.Outcome));
        Assert.Equal(0L, await world.InDomainAsync(1, Count));
    }

    [DatabaseFact]
    public async Task ExampleInAnItemThatCameInWhileTheOthersWereLookedInIsRefused()
    {
        await using var world = await ContentWorld.CreateAsync();
        await using var other = await ContentTransaction.BeginAsync(world.DataSource, ContentActor.Of(SystemWork.GlossaryCheck), 1, Token);
        await ExampleTurn.TakeAsync(other.AsCustodyScope(), 1, Token);

        var recording = RecordAsync(world, "Exemplo zqx inteiro");
        await Contention.UntilSomeoneWaitsAsync(world, writing: recording);
        _ = await ItemAsync(world, 1);
        await other.CommitAsync(Token);

        Assert.Equal((GlossaryOutcome.ExampleInTheMaterial, 0L), ((await recording).Outcome, await world.InDomainAsync(1, Count)));
    }

    [DatabaseFact]
    public async Task CategoriesWithAnExampleInTheMaterialAreNamedOnceAndInTheirOrder()
    {
        await using var world = await ContentWorld.CreateAsync();
        var corrupted = await ItemAsync(world, 1);
        _ = await world.Writer.AddItemTextAsync(1, ItemTexts.Of("somente aqui zqx"), Token);
        await CorruptAsync(world, corrupted);

        var (categories, unopened) = await new ExampleCheck(world.DataSource, world.Reader).CategoriesInTheMaterialAsync(
            1, [new("zqx-b", "somente aqui"), new("zqx-c", "ausente zqx"), new("zqx-a", "outro texto"), new("zqx-b", "aqui zqx")], Token);

        Assert.Equal(["zqx-b", "zqx-a"], categories);
        Assert.Equal(1, unopened);
    }

    /// <summary>A text under a key declared lost opens to no one ever again: counted, it would refuse every version from then on.</summary>
    [DatabaseFact]
    public async Task TextUnderAKeyDeclaredLostIsNotCountedAsUnopenedForTheCategories()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await ItemAsync(world, 1);
        Assert.True(KeyLossScope.TryRead("texto-bruto/1/v1", out var scope));
        var declared = await new CustodyChain(world.DataSource).AppendAsync(CustodyEvent.KeyLossDeclared(scope!, KeyLossAttempts.SafekeepingCopy), Token);

        var (categories, unopened) = await new ExampleCheck(world.DataSource, world.Reader).CategoriesInTheMaterialAsync(1, [new("zqx-a", "ausente zqx")], Token);

        Assert.Equal(CustodyOutcome.Appended, declared.Outcome);
        Assert.Empty(categories);
        Assert.Equal(0, unopened);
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
        using var without = SyntheticCustody.Holding("mapa-reversao/1/v1");

        var refused = await world.GlossaryWith(without).RecordAsync(1, Curator, new GlossaryDraft("t", "s", "c", "ausente zqx"), Token);

        Assert.Equal((new GlossaryRecording(GlossaryOutcome.MaterialNotOpened, 2), 0L), (refused, await world.InDomainAsync(1, Count)));
    }

    /// <summary>The first byte is of the header, which says the label, and the last one is of the text.</summary>
    [DatabaseTheory]
    [InlineData("0")]
    [InlineData("length(raw_text) - 1")]
    public async Task ItemWhoseTextIsCorruptedIsCountedAndDoesNotStopTheCheck(string at)
    {
        await using var world = await ContentWorld.CreateAsync();
        var corrupted = await ItemAsync(world, 1);
        _ = await world.Writer.AddItemTextAsync(1, ItemTexts.Of("somente aqui zqx"), Token);
        await CorruptAsync(world, corrupted, at);

        var refused = await RecordAsync(world, "ausente zqx");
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
    public async Task ConflictThatDoesNotPassCountsTheItemAfterTenAttempts()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await ItemAsync(world, 1);
        await ReversalReveals.RefuseTheFirstInTheChainAsync(world, "raw_text_read", 99, "40001");

        var refused = await RecordAsync(world, "ausente zqx");

        Assert.Equal((new GlossaryRecording(GlossaryOutcome.MaterialNotOpened, 1), 10L), (refused, await world.ScalarAsync(ReversalReveals.AttemptsInTheChain)));
    }

    [DatabaseFact]
    public async Task ConflictThatDoesNotPassOpensNoneOfTheItemsReadTogether()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await ItemAsync(world, 1);
        _ = await ItemAsync(world, 1);
        await ReversalReveals.RefuseTheFirstInTheChainAsync(world, "pseudonymized_text_read", 99, "40001");

        var refused = await RecordAsync(world, "outro texto");

        Assert.Equal(new GlossaryRecording(GlossaryOutcome.MaterialNotOpened, 2), refused);
        Assert.Equal((10L, 0L), (await world.ScalarAsync(ReversalReveals.AttemptsInTheChain), await world.ScalarAsync(Writings)));
    }

    /// <summary>Whoever else writes to the chain meets the check once, and not at every text of the domain: the events of the items read together come from one transaction.</summary>
    [DatabaseTheory]
    [InlineData(3, 1L)]
    [InlineData(2, 2L)]
    public async Task ReadingsOfTheItemsReadTogetherEnterTheChainInOneTransaction(int together, long writings)
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await ItemAsync(world, 1);
        _ = await ItemAsync(world, 1);
        _ = await world.Writer.AddItemTextAsync(1, ItemTexts.Of("somente aqui zqx"), Token);

        var (categories, unopened) = await new ExampleCheck(world.DataSource, world.Reader) { ItemsTogether = together }
            .CategoriesInTheMaterialAsync(1, [new("zqx-a", "somente aqui")], Token);

        Assert.Equal(["zqx-a"], categories);
        Assert.Equal(0, unopened);
        Assert.Equal((writings, 5L), (await world.ScalarAsync(Writings), await world.ScalarAsync("SELECT count(*) FROM public.custody_event WHERE step LIKE '%text_read'")));
    }

    /// <summary>The check is stopped at its last item, with the others in the chain and not committed, so that the other writer meets it; both are kept once it goes on.</summary>
    [DatabaseTheory]
    [InlineData("block", "Read")]
    [InlineData("annotation", "Recorded")]
    [InlineData("batch", "Opened")]
    [InlineData("entry", "Recorded")]
    public async Task WhoeverWritesToTheChainDuringTheCheckIsServed(string writer, string expected)
    {
        await using var world = await ContentWorld.CreateAsync();
        var assigned = await world.AssignedItemAsync();
        var last = await ItemAsync(world, 1);
        await SeededAnnotations.VersionAsync(world.DataSource, 1);
        await SeededCampaigns.CoverAsync(world.DataSource.ConnectionString, 1);
        var row = await SeededAnnotations.InOpenCampaignAsync(world.DataSource, SeededAnnotations.Row(1, 1, assigned));
        await world.Database.ExecuteAsSuperuserAsync(
            "CREATE FUNCTION public.zqx_wait() RETURNS trigger LANGUAGE plpgsql AS $f$ BEGIN PERFORM pg_catalog.pg_advisory_xact_lock(1); RETURN NEW; END $f$; "
            + $"CREATE TRIGGER zqx_wait BEFORE INSERT ON public.custody_event FOR EACH ROW WHEN (NEW.step = 'raw_text_read' AND NEW.item_id = {last}) EXECUTE FUNCTION public.zqx_wait()");

        var (check, written) = await Contention.WhileHeldAsync(world, DuringTheCheckAsync, "SELECT pg_advisory_xact_lock(1)", "SELECT 1", sessions: 2);

        Assert.Equal((new GlossaryRecording(GlossaryOutcome.Recorded), expected), (check, written));

        async Task<(GlossaryRecording Check, string Written)> DuringTheCheckAsync()
        {
            var check = RecordAsync(world, "ausente zqx");
            await Contention.UntilSomeoneWaitsAsync(world, writing: check);
            var written = await WritingAsync(world, writer, assigned, row);
            return (await check, written);
        }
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
    private static Task CorruptAsync(ContentWorld world, long item, string at = "length(raw_text) - 1") =>
        world.Database.ExecuteAsSuperuserAsync(
            "ALTER TABLE content.item_text DISABLE TRIGGER USER; "
            + $"UPDATE content.item_text SET raw_text = set_byte(raw_text, {at}, get_byte(raw_text, {at}) # 1) WHERE id = @id; "
            + "ALTER TABLE content.item_text ENABLE TRIGGER USER",
            ("id", item));

    private static async Task<string> WritingAsync(ContentWorld world, string writer, long item, AnnotationRow row) => writer switch
    {
        "block" => (await new MaterialReader(world.DataSource, world.Content).OpenAsync(world.Actor, 1, [item], Token)).Outcome.ToString(),
        "annotation" => (await new Annotations(world.DataSource, TimeProvider.System, SeededAnnotations.Alike).RecordAsync(row, Token)).Outcome.ToString(),
        "batch" => (await IngestionWorld.BatchesOf(world).OpenAsync(new BatchOpening(1, 1), Token)).Outcome.ToString(),
        _ => (await RecordAsync(world, "outro ausente zqx")).Outcome.ToString(),
    };

    private static Task<long> ItemAsync(ContentWorld world, int domainId) =>
        world.Writer.AddPseudonymizedItemAsync(domainId, ItemTexts.PseudonymizedItem(Raw, "texto sanitizado zqx", Pseudonymized), Token);

    private static Task<GlossaryRecording> RecordAsync(ContentWorld world, string example) =>
        world.Glossary.RecordAsync(1, Curator, new GlossaryDraft("zqx-termo", "zqx-sentido", "zqx-contexto", example), Token);
}
