using Core.Persistence.Content;
using Core.Persistence.Content.Reading;
using Core.Persistence.Custody;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Reversal;

namespace Core.Persistence.Tests.Content;

/// <summary>What a person is told when the database refuses the reading of a pseudonymized text: nothing opens, nothing is recorded, and the answer says why.</summary>
[Trait("Category", "Database")]
public sealed class ReadingRefusedByTheDatabaseTests
{
    private const string Readings = "SELECT count(*) FROM public.custody_event WHERE step = 'pseudonymized_text_read'";
    private const string ReadBy = "SELECT concat_ws('|', actor_person_id, item_id) FROM public.custody_event WHERE step = 'pseudonymized_text_read' ORDER BY actor_person_id";
    private const string AnotherEvent =
        "INSERT INTO public.custody_event (actor_system, item_kind, item_id, step, reason) VALUES (true, 'person', 1, 'person_created', 'administrative_act')";
    private const string BeforeTheEvent = "CREATE TRIGGER zqx_refuses BEFORE INSERT ON public.custody_event";
    private const string AtTheCommit = "CREATE CONSTRAINT TRIGGER zqx_refuses AFTER INSERT ON public.custody_event DEFERRABLE INITIALLY DEFERRED";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task SpanOfATextWhoseReadingIsNotRecordedSaysSo()
    {
        await using var world = await ContentWorld.CreateAsync();
        var marker = Assert.Single(PseudonymizedTexts.Draw(1));
        var item = await world.Writer.AddPseudonymizedItemAsync(1, PseudonymizedTexts.Holding(marker), Token);
        await SeededAssignments.EveryoneAsync(world.Database, 1);
        await SeededAnnotations.VersionAsync(world.DataSource, 1);
        var author = Assert.NotNull(world.Actor.Author.PersonId);
        var span = new AnnotationSpan(0, marker.Length, await world.ClearanceAsync(item));
        var annotation = Assert.NotNull((await SeededAnnotations.TryRecordAsync(world.DataSource, SeededAnnotations.Row(1, author, item) with { Span = span })).Id);
        await RefuseReadingsAsync(world, BeforeTheEvent, "true", "CE002");

        var read = await new AnnotatedSpanReader(world.DataSource, Reader(world), (text, start, end) => text[start..end]).ReadAsync(world.Actor, 1, annotation, Token);

        Assert.Equal((AnnotatedSpanOutcome.NotOpened, ContentReadOutcome.NotRecorded, null), (read.Outcome, read.Item, read.Text));
    }

    [DatabaseFact]
    public async Task BlockIsReadInOneSerializableTransaction()
    {
        await using var world = await ContentWorld.CreateAsync();
        var item = await world.AssignedItemAsync();
        await RefuseReadingsAsync(world, BeforeTheEvent, "pg_catalog.current_setting('transaction_isolation') <> 'serializable'", "CE002");

        var block = await Reader(world).OpenAsync(world.Actor, 1, [item], Token);

        Assert.Equal((ContentReadOutcome.Read, 1L), (block.Outcome, await world.ScalarAsync(Readings)));
    }

    [DatabaseFact]
    public async Task ConflictMetAtTheCommitOpensNothing()
    {
        await using var world = await ContentWorld.CreateAsync();
        var item = await world.AssignedItemAsync();
        await RefuseReadingsAsync(world, AtTheCommit, "true", "40001");

        var block = await Reader(world).OpenAsync(world.Actor, 1, [item], Token);

        Assert.Equal(
            (ContentReadOutcome.NotRecorded, CustodyOutcome.Conflict, 0, 0L),
            (block.Outcome, block.Refusal?.Outcome, block.Items.Count, await world.ScalarAsync(Readings)));
    }

    /// <summary>A block or an item meets another writer of the chain, such as the check of the examples, and is opened once that one is done.</summary>
    [DatabaseTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConflictThatPassesIsTriedAgainAndRecordedOnce(bool once)
    {
        await using var world = await ContentWorld.CreateAsync();
        var item = await world.AssignedItemAsync();
        await ReversalReveals.RefuseTheFirstInTheChainAsync(world, "pseudonymized_text_read", 9, "40001");

        var block = once ? await Reader(world).OpenOnceAsync(world.Actor, 1, item, 0, Token) : await Reader(world).OpenAsync(world.Actor, 1, [item], Token);

        Assert.Equal((ContentReadOutcome.Read, 1L, 10L), (block.Outcome, await world.ScalarAsync(Readings), await world.ScalarAsync(ReversalReveals.AttemptsInTheChain)));
    }

    /// <summary>Two people whose openings wait for the same link of the chain, which another event then takes, open their blocks all the same, with a reading recorded for each.</summary>
    [DatabaseFact]
    public async Task BlocksOfTwoPeopleOpenedAtOnceAreBothReadAndRecorded()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        long[] people = [world.First, world.Second];
        var item = await world.ItemAsync();
        foreach (var person in people)
        {
            _ = await world.AssignAsync(item, person);
        }

        var blocks = await Contention.WhileHeldAsync(
            world.Content,
            () => Task.WhenAll(people.Select(person => Reader(world.Content).OpenAsync(ContentActor.Person(person), 1, [item], Token))),
            AnotherEvent,
            "SELECT 1",
            sessions: 2);

        Assert.Equal([ContentReadOutcome.Read, ContentReadOutcome.Read], blocks.Select(block => block.Outcome));
        Assert.Equal(people.Order().Select(person => $"{person}|{item}"), await world.Content.Database.FirstColumnAsOwnerAsync(ReadBy));
    }

    private static MaterialReader Reader(ContentWorld world) => new(world.DataSource, world.Content);

    private static async Task RefuseReadingsAsync(ContentWorld world, string trigger, string condition, string code) =>
        _ = await world.AsSuperuserAsync(
            "CREATE FUNCTION public.zqx_refuses() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $f$ "
            + $"BEGIN RAISE EXCEPTION 'zqx' USING ERRCODE = '{code}'; END $f$; "
            + $"{trigger} FOR EACH ROW WHEN (NEW.step = 'pseudonymized_text_read' AND {condition}) EXECUTE FUNCTION public.zqx_refuses()");
}
