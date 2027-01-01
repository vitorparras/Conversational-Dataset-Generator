using Core.Persistence.Content;
using Core.Persistence.Content.Glossary;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Glossary;

/// <summary>A new entry sent more than once by who writes it is one entry, with one confirmation; what differs in a text, in who writes or in being in force is another entry.</summary>
[Trait("Category", "Database")]
public sealed class GlossarySentAgainTests
{
    private const long Curator = 3;
    private const string Count = "SELECT count(*) FROM content.glossary_entry";
    private const string Confirmations = "SELECT count(*) FROM public.custody_event WHERE step = 'free_text_confirmed'";

    private static readonly GlossaryDraft Entry = new("zqx-termo", "zqx-sentido", "zqx-contexto", "zqx-exemplo") { CommonMeaning = "zqx-comum", Distinction = "zqx-distincao" };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseTheory]
    [InlineData(true, 1L)]
    [InlineData(false, 0L)]
    public async Task NewEntrySentTwiceAtOnceIsRecordedOnce(bool confirmed, long confirmations)
    {
        await using var world = await ContentWorld.CreateAsync();
        var entry = Entry with { Confirmed = confirmed };

        var recordings = await Contention.WhileHeldAsync(
            world,
            () => Task.WhenAll(world.Glossary.RecordAsync(1, Curator, entry, Token), world.Glossary.RecordAsync(1, Curator, entry, Token)),
            "LOCK TABLE content.glossary_entry IN SHARE MODE",
            "SELECT 1",
            sessions: 2);

        Assert.Equal([GlossaryOutcome.Recorded, GlossaryOutcome.AlreadyRecorded], recordings.Select(recording => recording.Outcome).Order());
        Assert.Equal((1L, confirmations), (await world.AsSuperuserInDomainAsync(1, Count), await world.ScalarAsync(Confirmations)));
    }

    /// <summary>A new entry is not recorded while the same person has the turn, which is what keeps two sent at once from being two.</summary>
    [DatabaseFact]
    public async Task NewEntryWaitsForTheTurnOfThePerson()
    {
        await using var world = await ContentWorld.CreateAsync();
        await using var other = await ContentTransaction.BeginAsync(world.DataSource, ContentActor.Person(Curator), 1, Token);
        await NewTextTurn.TakeAsync(other.AsCustodyScope(), 1, Curator, Token);

        var recording = world.Glossary.RecordAsync(1, Curator, Entry, Token);
        await Contention.UntilSomeoneWaitsAsync(world, writing: recording);
        await other.CommitAsync(Token);

        Assert.Equal((GlossaryOutcome.Recorded, 1L), ((await recording).Outcome, await world.AsSuperuserInDomainAsync(1, Count)));
    }

    [DatabaseFact]
    public async Task EntryThatAnswersADoubtSentTwiceAtOnceIsRecordedOnce()
    {
        await using var world = await ContentWorld.CreateAsync();
        var entry = Entry with { Answers = [await world.RaiseDoubtAsync(Entry.Term!)] };

        var recordings = await Contention.WhileHeldAsync(
            world,
            () => Task.WhenAll(world.Glossary.RecordAsync(1, Curator, entry, Token), world.Glossary.RecordAsync(1, Curator, entry, Token)),
            "LOCK TABLE content.glossary_entry IN SHARE MODE",
            "SELECT 1",
            sessions: 2);

        Assert.Single(recordings, recording => recording.Outcome == GlossaryOutcome.Recorded);
        Assert.Single(recordings, recording => recording.Outcome == GlossaryOutcome.DoubtNotOpen);
        Assert.Equal(1L, await world.AsSuperuserInDomainAsync(1, Count));
    }

    [DatabaseFact]
    public async Task EntrySentAgainWithOtherSpacesAroundAndABlankForAnAbsentTextIsTheSame()
    {
        await using var world = await ContentWorld.CreateAsync();
        var entry = Entry with { CommonMeaning = null, Distinction = null };
        await RecordedAsync(world, entry);

        var again = await world.Glossary.RecordAsync(1, Curator, entry with { Term = " zqx-termo ", CommonMeaning = " " }, Token);

        Assert.Equal((GlossaryOutcome.AlreadyRecorded, 1L), (again.Outcome, await world.AsSuperuserInDomainAsync(1, Count)));
    }

    [DatabaseTheory]
    [InlineData(nameof(GlossaryDraft.Term))]
    [InlineData(nameof(GlossaryDraft.Meaning))]
    [InlineData(nameof(GlossaryDraft.Context))]
    [InlineData(nameof(GlossaryDraft.Example))]
    [InlineData(nameof(GlossaryDraft.CommonMeaning))]
    [InlineData(nameof(GlossaryDraft.Distinction))]
    public async Task EntryWithOneTextChangedIsAnother(string changed)
    {
        await using var world = await ContentWorld.CreateAsync();
        await RecordedAsync(world, Entry);

        await RecordedAsync(world, new GlossaryDraft(Of(nameof(Entry.Term)), Of(nameof(Entry.Meaning)), Of(nameof(Entry.Context)), Of(nameof(Entry.Example)))
        {
            CommonMeaning = Of(nameof(Entry.CommonMeaning)),
            Distinction = Of(nameof(Entry.Distinction)),
        });

        Assert.Equal(2L, await world.AsSuperuserInDomainAsync(1, Count));

        string Of(string text) => text == changed ? "zqx-mudado" : (string)typeof(GlossaryDraft).GetProperty(text)!.GetValue(Entry)!;
    }

    [DatabaseFact]
    public async Task SameEntryByAnotherPersonIsAnother()
    {
        await using var world = await ContentWorld.CreateAsync();
        await RecordedAsync(world, Entry);
        await world.Database.RunAsOwnerAsync("INSERT INTO public.person (name, function_name) VALUES ('zqx-curator-b', 'Curadoria do acervo')");
        var other = await world.PersonAsync("zqx-curator-b");
        await SeededGrants.GrantAsync(world.Database, other, "zqx-domain-a", "Curadoria do acervo");

        var recorded = await world.Glossary.RecordAsync(1, other, Entry, Token);

        Assert.Equal((GlossaryOutcome.Recorded, 2L), (recorded.Outcome, await world.AsSuperuserInDomainAsync(1, Count)));
    }

    [DatabaseFact]
    public async Task EntryThatWasReplacedIsRecordedAgain()
    {
        await using var world = await ContentWorld.CreateAsync();
        await RecordedAsync(world, Entry);
        await world.CheckGlossaryAsync();
        await RecordedAsync(world, Entry with { Meaning = "zqx-mudado", Replaces = 1 });
        await world.CheckGlossaryAsync();

        await RecordedAsync(world, Entry);

        Assert.Equal(3L, await world.AsSuperuserInDomainAsync(1, Count));
    }

    [DatabaseFact]
    public async Task EntryThatCannotBeOpenedDoesNotStopANewOne()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await world.InDomainAfterAsync(
            $"SELECT set_config('app.actor', 'person:{Curator}', true)",
            1,
            "WITH written AS (INSERT INTO content.glossary_entry (domain_id, term, meaning, usage_context, example, dek_epoch, dek_wrapped, written_by) "
            + $"VALUES (1, '\\x01', '\\x01', '\\x01', '\\x01', 1, '\\x01', {Curator}) RETURNING id) "
            + "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason) "
            + $"SELECT {Curator}, false, 'glossary_entry', w.id, 'glossary_entry_written', 'administrative_act' FROM written w");

        await RecordedAsync(world, Entry);

        Assert.Equal(2L, await world.AsSuperuserInDomainAsync(1, Count));
    }

    private static async Task RecordedAsync(ContentWorld world, GlossaryDraft draft) =>
        Assert.Equal(GlossaryOutcome.Recorded, (await world.Glossary.RecordAsync(1, Curator, draft, Token)).Outcome);
}
