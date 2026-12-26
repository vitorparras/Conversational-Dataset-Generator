using Core.Persistence.Content;
using Core.Persistence.Content.Glossary;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Glossary;

/// <summary>
/// The queue of the entries still to be checked: an entry is written at once and seen by who annotates only once it holds, the one it changes holds until then, a check cut short goes on from where it was, and one
/// whose example is found is refused and takes the place of none. The database lets nothing but the check move an entry on.
/// </summary>
[Trait("Category", "Database")]
public sealed class GlossaryCheckingTests
{
    private const long Curator = 3;
    private const string Present = "somente aqui zqx";
    private const string States = "SELECT string_agg(state || ':' || checked_items || '/' || items_to_check, ',' ORDER BY id) FROM content.glossary_entry";
    private const string Refusals = "SELECT count(*) FROM public.custody_event WHERE step = 'glossary_example_refused'";
    private const string Readings = "SELECT count(*) || ':' || count(DISTINCT item_id) FROM public.custody_event WHERE step = 'raw_text_read'";
    private const string Events = "SELECT count(*) FROM public.custody_event";
    private const string AsTheCheck = "SELECT set_config('app.actor', 'system:glossary_check', true)";

    private static readonly GlossaryDraft Entry = new("zqx-termo", "zqx-sentido", "zqx-contexto", "ausente zqx");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task EntryWaitsUntilChecked()
    {
        await using var world = await ContentWorld.CreateAsync();
        await ItemAsync(world);

        await RecordedAsync(world, Entry);
        var (annotating, curating) = (await ReadAsync(world, 1), Assert.Single(await ReadAsync(world, Curator)));
        await world.CheckGlossaryAsync();

        Assert.Empty(annotating);
        Assert.Equal((new GlossaryEntryCheck(GlossaryEntryState.Checking, 0, 0, 0), false, "ausente zqx"), (curating.Check, curating.IsInForce, curating.Example));
        Assert.Equal((new GlossaryEntryCheck(GlossaryEntryState.Holds, 1, 1, 0), true), (Assert.Single(await ReadAsync(world, 1)).Check, Assert.Single(await ReadAsync(world, 1)).IsInForce));
    }

    [DatabaseFact]
    public async Task EntryBeingChangedHoldsUntilTheChangeIsChecked()
    {
        await using var world = await ContentWorld.CreateAsync();
        await RecordedAsync(world, Entry);
        await world.CheckGlossaryAsync();

        await RecordedAsync(world, Entry with { Meaning = "zqx-mudado", Replaces = 1 });
        var before = Assert.Single(await ReadAsync(world, 1));
        var changing = Assert.Single(await ReadAsync(world, Curator), entry => entry.Id == 1);
        var twice = await world.Glossary.RecordAsync(1, Curator, Entry with { Meaning = "zqx-outro", Replaces = 1 }, Token);
        await world.CheckGlossaryAsync();

        Assert.Equal(("zqx-sentido", true, null), (before.Meaning, before.IsInForce, before.ReplacedBy));
        Assert.Equal((true, true), (changing.ChangeInCheck, changing.IsInForce));
        Assert.Equal(GlossaryOutcome.NotInForce, twice.Outcome);
        Assert.Equal("zqx-mudado", Assert.Single(await ReadAsync(world, 1), entry => entry.IsInForce).Meaning);
    }

    /// <summary>The first process ends after one of the three items, and another goes on: no item is looked in twice.</summary>
    [DatabaseFact]
    public async Task InterruptedCheckResumes()
    {
        await using var world = await ContentWorld.CreateAsync();
        foreach (var _ in new int[3])
        {
            await ItemAsync(world);
        }

        await RecordedAsync(world, Entry);

        var step = await new GlossaryChecking(world.DataSource, world.Content, new ExampleCheck(world.DataSource, world.Reader) { ItemsTogether = 1 }).StepAsync(1, Token);
        var interrupted = await world.AsSuperuserInDomainAsync(1, States);
        await world.CheckGlossaryAsync();

        Assert.Equal((new GlossaryCheckStep(1, GlossaryEntryState.Checking), "checking:1/3"), (step, interrupted));
        Assert.Equal(("holds:3/3", "3:3"), (await world.AsSuperuserInDomainAsync(1, States), await world.ScalarAsync(Readings)));
    }

    [DatabaseFact]
    public async Task FoundExampleIsRefusedAndSaid()
    {
        await using var world = await ContentWorld.CreateAsync();
        await ItemAsync(world);

        await RecordedAsync(world, Entry with { Example = Present });
        await world.CheckGlossaryAsync();

        var said = Assert.Single(await ReadAsync(world, Curator));
        Assert.Equal((GlossaryEntryState.Refused, true, false, ""), (said.Check.State, said.Check.FoundTheExample, said.IsInForce, said.Example));
        Assert.Empty(await ReadAsync(world, 1));
        Assert.Equal(1L, await world.ScalarAsync(Refusals));
    }

    [DatabaseFact]
    public async Task EntryThatWasRefusedTakesThePlaceOfNone()
    {
        await using var world = await ContentWorld.CreateAsync();
        await ItemAsync(world);
        await RecordedAsync(world, Entry);
        await world.CheckGlossaryAsync();
        await RecordedAsync(world, Entry with { Example = Present, Replaces = 1 });
        await world.CheckGlossaryAsync();

        var first = Assert.Single(await ReadAsync(world, Curator), entry => entry.Id == 1);
        await RecordedAsync(world, Entry with { Meaning = "zqx-mudado", Replaces = 1 });
        await world.CheckGlossaryAsync();

        Assert.Equal((true, false, null), (first.IsInForce, first.ChangeInCheck, first.ReplacedBy));
        Assert.Equal(3, Assert.Single(await ReadAsync(world, 1), entry => entry.IsInForce).Id);
    }

    [DatabaseFact]
    public async Task DoubtAnsweredByAnEntryThatWasRefusedIsOpenAgain()
    {
        await using var world = await ContentWorld.CreateAsync();
        await ItemAsync(world);
        var doubt = await world.RaiseDoubtAsync(Entry.Term!);
        await RecordedAsync(world, Entry with { Example = Present, Answers = [doubt] });
        var inCheck = await OpenAsync(world);
        await world.CheckGlossaryAsync();
        var refused = await OpenAsync(world);

        await RecordedAsync(world, Entry with { Answers = [doubt] });
        await world.CheckGlossaryAsync();

        Assert.Equal((0, 1, 0), (inCheck, refused, await OpenAsync(world)));
    }

    [DatabaseTheory]
    [InlineData("SELECT set_config('app.actor', 'person:3', true)", "state = 'holds'")]
    [InlineData("SELECT set_config('app.actor', 'system:copy', true)", "state = 'holds'")]
    [InlineData(AsTheCheck, "checked_to = checked_to - 1")]
    public async Task OnlyTheCheckMovesAnEntryOnAndNeverBack(string actor, string change)
    {
        await using var world = await ContentWorld.CreateAsync();
        await RecordedAsync(world, Entry);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.InDomainAfterAsync(actor, 1, $"UPDATE content.glossary_entry SET {change}"));

        Assert.Equal(("CE006", "checking:0/0"), (refused.SqlState, await world.AsSuperuserInDomainAsync(1, States)));
    }

    [DatabaseTheory]
    [InlineData("ausente zqx", "refused")]
    [InlineData(Present, "holds")]
    public async Task EntryWhoseCheckEndedIsNotMovedByTheCheck(string example, string state)
    {
        await using var world = await ContentWorld.CreateAsync();
        await ItemAsync(world);
        await RecordedAsync(world, Entry with { Example = example });
        await world.CheckGlossaryAsync();

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.InDomainAfterAsync(AsTheCheck, 1, $"UPDATE content.glossary_entry SET state = '{state}'"));

        Assert.Equal("CE006", refused.SqlState);
    }

    [DatabaseFact]
    public async Task ApplicationDoesNotSayHowAnEntryIsBorn()
    {
        await using var world = await ContentWorld.CreateAsync();

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.InDomainAfterAsync(
            "SELECT set_config('app.actor', 'person:3', true)",
            1,
            "INSERT INTO content.glossary_entry (domain_id, term, meaning, usage_context, example, dek_epoch, dek_wrapped, written_by, state) "
            + "VALUES (1, '\\x01', '\\x01', '\\x01', '\\x01', 1, '\\x01', 3, 'holds')"));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
    }

    /// <summary>The chain takes no event of who is not active any more: the entry is refused all the same.</summary>
    [DatabaseFact]
    public async Task ExampleOfWhoIsNoLongerActiveIsRefusedWithoutTheEvent()
    {
        await using var world = await ContentWorld.CreateAsync();
        await ItemAsync(world);
        await RecordedAsync(world, Entry with { Example = Present });
        await world.Database.RunAsOwnerAsync("UPDATE public.person SET active = false WHERE id = 3");

        await world.CheckGlossaryAsync();

        Assert.Equal(("refused:1/1", 0L), (await world.AsSuperuserInDomainAsync(1, States), await world.ScalarAsync(Refusals)));
    }

    /// <summary>No one ever opens the example again: left waiting, it would keep every entry after it in the queue.</summary>
    [DatabaseFact]
    public async Task ExampleUnderAKeyDeclaredLostIsRefusedAndTheQueueGoesOn()
    {
        await using var world = await ContentWorld.CreateAsync();
        await RecordedAsync(world, Entry);
        await RecordedAsync(world, Entry with { Term = "zqx-outro" });
        Assert.True(KeyLossScope.TryRead("texto-bruto/1/v1", out var scope));
        Assert.Equal(CustodyOutcome.Appended, (await new CustodyChain(world.DataSource).AppendAsync(CustodyEvent.KeyLossDeclared(scope!, KeyLossAttempts.SafekeepingCopy), Token)).Outcome);

        await world.CheckGlossaryAsync();

        Assert.Equal(("refused:0/0,refused:0/0", 0L), (await world.AsSuperuserInDomainAsync(1, States), await world.ScalarAsync(Refusals)));
    }

    [DatabaseTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EntrySentAgainIsNotCheckedAgain(bool held)
    {
        await using var world = await ContentWorld.CreateAsync();
        await ItemAsync(world);
        await RecordedAsync(world, Entry);
        await (held ? world.CheckGlossaryAsync() : Task.CompletedTask);
        var (states, events) = (await world.AsSuperuserInDomainAsync(1, States), await world.ScalarAsync(Events));

        var again = await world.Glossary.RecordAsync(1, Curator, Entry, Token);

        Assert.Equal(GlossaryOutcome.AlreadyRecorded, again.Outcome);
        Assert.Equal((states, events), (await world.AsSuperuserInDomainAsync(1, States), await world.ScalarAsync(Events)));
    }

    /// <summary>The text that came in was looked in by who wrote it, which withheld the example of the entry still in checking.</summary>
    [DatabaseFact]
    public async Task ExampleWithheldDuringTheCheckIsRefused()
    {
        await using var world = await ContentWorld.CreateAsync();
        await RecordedAsync(world, Entry);
        await new ExampleWithholding(world.DataSource, world.Content).WithholdAsync(1, null, ["texto com ausente zqx"], Token);

        await world.CheckGlossaryAsync();

        Assert.Equal("refused:0/0", await world.AsSuperuserInDomainAsync(1, States));
    }

    /// <summary>More items come in while the check waits for its turn to end than it looks in at once: it goes on, and finds the example in the last of them.</summary>
    [DatabaseFact]
    public async Task CheckGoesOnWhenMoreItemsArrivedThanItLooksInAtOnce()
    {
        await using var world = await ContentWorld.CreateAsync();
        await RecordedAsync(world, Entry with { Example = Present });
        await using var other = await ContentTransaction.BeginAsync(world.DataSource, ContentActor.Of(SystemWork.GlossaryCheck), 1, Token);
        await ExampleTurn.TakeAsync(other.AsCustodyScope(), 1, Token);

        var step = new GlossaryChecking(world.DataSource, world.Content, new ExampleCheck(world.DataSource, world.Reader) { ItemsTogether = 1 }).StepAsync(1, Token);
        await Contention.UntilSomeoneWaitsAsync(world, writing: step);
        _ = await world.Writer.AddItemTextAsync(1, ItemTexts.Of("outro texto zqx"), Token);
        _ = await ItemAsync(world);
        await other.CommitAsync(Token);
        _ = await step;
        var halfway = await world.AsSuperuserInDomainAsync(1, States);
        await world.CheckGlossaryAsync();

        Assert.Equal(("checking:1/2", "refused:2/2"), (halfway, await world.AsSuperuserInDomainAsync(1, States)));
    }

    /// <summary>Two processes at the same entry: the one that comes second does not write over what the first said.</summary>
    [DatabaseFact]
    public async Task CheckMovedByAnotherProcessIsNotWrittenOver()
    {
        await using var world = await ContentWorld.CreateAsync();
        await RecordedAsync(world, Entry);
        await using var other = await ContentTransaction.BeginAsync(world.DataSource, ContentActor.Of(SystemWork.GlossaryCheck), 1, Token);
        await ExampleTurn.TakeAsync(other.AsCustodyScope(), 1, Token);

        var step = world.Checking.StepAsync(1, Token);
        await Contention.UntilSomeoneWaitsAsync(world, writing: step);
        await using var moved = other.CreateCommand("UPDATE content.glossary_entry SET state = 'refused', checked_items = 7, items_to_check = 7");
        _ = await moved.ExecuteNonQueryAsync(Token);
        await other.CommitAsync(Token);

        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => step);
        Assert.Equal("refused:7/7", await world.AsSuperuserInDomainAsync(1, States));
    }

    private static Task<long> ItemAsync(ContentWorld world) => world.Writer.AddItemTextAsync(1, ItemTexts.Of(Present), Token);

    private static async Task RecordedAsync(ContentWorld world, GlossaryDraft draft) =>
        Assert.Equal(GlossaryOutcome.Recorded, (await world.Glossary.RecordAsync(1, Curator, draft, Token)).Outcome);

    private static async Task<IReadOnlyList<GlossaryEntry>> ReadAsync(ContentWorld world, long person)
    {
        var read = await world.Glossary.ReadAsync(ContentActor.Person(person), 1, Token);
        Assert.NotNull(read);
        return read;
    }

    private static async Task<int?> OpenAsync(ContentWorld world) => (await world.Doubts.ReadOpenAsync(ContentActor.Person(Curator), 1, Token))?.Count;
}
