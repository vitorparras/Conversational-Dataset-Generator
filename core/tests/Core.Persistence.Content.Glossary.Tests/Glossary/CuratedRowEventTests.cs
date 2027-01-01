using Core.Persistence.Content.Criteria;
using Core.Persistence.Content.Glossary;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Reversal;
using Npgsql;

namespace Core.Persistence.Tests.Glossary;

/// <summary>An entry of the glossary, a doubt about a term and a decision of criterion enter the database only with the event of the person who wrote them, and the event says nothing of the text.</summary>
[Trait("Category", "Database")]
public sealed class CuratedRowEventTests
{
    private const long Annotator = 1;
    private const long Curator = 3;
    private const string Term = "zqx-termo";

    private const string Told =
        "SELECT string_agg(concat_ws(':', item_kind, item_id, step, reason, actor_person_id, coalesce(reference, '-')), ',' ORDER BY sequence) FROM public.custody_event "
        + "WHERE step IN ('glossary_entry_written', 'glossary_doubt_raised', 'criterion_decided')";

    private const string Kept =
        "SELECT (SELECT count(*) FROM content.glossary_entry) + (SELECT count(*) FROM content.glossary_doubt) + (SELECT count(*) FROM content.criterion_decision)";

    private const string NoEvent = "SELECT count(*) FROM written";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task EachWritingLeavesTheEventOfItsAuthorWithTheNumberAndNoText()
    {
        await using var world = await ContentWorld.CreateAsync();

        _ = await world.RaiseDoubtAsync(Term);
        Assert.Equal(GlossaryOutcome.Recorded, (await world.Glossary.RecordAsync(1, Curator, new(Term, "zqx-sentido", "zqx-contexto", "zqx-exemplo"), Token)).Outcome);
        Assert.Equal(CriterionOutcome.Recorded, await world.Criteria.RecordAsync(1, Curator, new("zqx-pergunta", "zqx-decisao", "zqx-razao"), Token));

        Assert.Equal(
            "glossary_doubt:1:glossary_doubt_raised:administrative_act:1:-,glossary_entry:1:glossary_entry_written:administrative_act:3:-,criterion_decision:1:criterion_decided:administrative_act:3:-",
            await world.ScalarAsync(Told));
    }

    [DatabaseTheory]
    [InlineData("glossary_entry")]
    [InlineData("glossary_doubt")]
    [InlineData("criterion_decision")]
    public async Task RowWithoutItsEventIsRefusedAtTheCommit(string table)
    {
        await using var world = await ContentWorld.CreateAsync();
        var row = await RowAsync(world, table);

        Assert.Equal("CE005", await RefusalAsync(world, row, NoEvent));
        Assert.Equal(0L, await world.AsSuperuserInDomainAsync(1, Kept));
    }

    [DatabaseTheory]
    [InlineData("glossary_entry")]
    [InlineData("glossary_doubt")]
    [InlineData("criterion_decision")]
    public async Task EventOfAnotherPersonOfAnotherRowOrOfBeforeIsNotTheOneOfTheRow(string table)
    {
        await using var world = await ContentWorld.CreateAsync();
        var row = await RowAsync(world, table);
        foreach (var number in Enumerable.Range(1, 3))
        {
            await world.Database.RunAsOwnerAsync(EventOf(row, row.Author, $"{number}"));
        }

        Assert.Equal("CE005", await RefusalAsync(world, row, NoEvent));
        Assert.Equal("CE005", await RefusalAsync(world, row, EventOf(row, row.Another, "w.id") + " FROM written w"));
        Assert.Equal("CE005", await RefusalAsync(world, row, EventOf(row, row.Author, "w.id + 1") + " FROM written w"));
        Assert.Equal(0L, await world.AsSuperuserInDomainAsync(1, Kept));
    }

    [DatabaseFact]
    public async Task EventIsAskedForInEverySessionEvenTheOneThatReplicates()
    {
        await using var world = await ContentWorld.CreateAsync();

        var enabled = await world.ScalarAsync(
            "SELECT string_agg(tgname || ':' || tgenabled::text, ',' ORDER BY tgname) FROM pg_catalog.pg_trigger "
            + "WHERE tgname IN ('glossary_entry_needs_event', 'glossary_doubt_needs_event', 'criterion_decision_needs_event')");

        Assert.Equal("criterion_decision_needs_event:A,glossary_doubt_needs_event:A,glossary_entry_needs_event:A", enabled);
    }

    [DatabaseFact]
    public async Task DoubtWhoseEventMeetsAnotherWriterOfTheChainIsRaisedOnce()
    {
        await using var world = await ContentWorld.CreateAsync();
        await ReversalReveals.RefuseTheFirstInTheChainAsync(world, "glossary_doubt_raised", 1, PostgresErrorCodes.SerializationFailure);

        _ = await world.RaiseDoubtAsync(Term);

        Assert.Equal((1L, 1L, 2L), (await world.AsSuperuserInDomainAsync(1, Kept), await ReversalReveals.CountOfStepAsync(world, "glossary_doubt_raised"), await world.ScalarAsync(ReversalReveals.AttemptsInTheChain)));
    }

    [DatabaseFact]
    public async Task EntryThatTheServerEndsForADeadlockIsRecordedOnce()
    {
        await using var world = await ContentWorld.CreateAsync();
        await ReversalReveals.RefuseTheFirstInTheChainAsync(world, "glossary_entry_written", 1, PostgresErrorCodes.DeadlockDetected);

        var written = await world.Glossary.RecordAsync(1, Curator, new(Term, "zqx-sentido", "zqx-contexto", "zqx-exemplo"), Token);

        Assert.Equal(GlossaryOutcome.Recorded, written.Outcome);
        Assert.Equal((1L, 1L, 2L), (await world.AsSuperuserInDomainAsync(1, Kept), await ReversalReveals.CountOfStepAsync(world, "glossary_entry_written"), await world.ScalarAsync(ReversalReveals.AttemptsInTheChain)));
    }

    [DatabaseFact]
    public async Task DoubtWhoseEventTheChainNeverTakesIsNotRaised()
    {
        await using var world = await ContentWorld.CreateAsync();
        var item = await world.AssignedItemAsync();
        await ReversalReveals.RefuseTheFirstInTheChainAsync(world, "glossary_doubt_raised", 99, PostgresErrorCodes.SerializationFailure);

        var outcome = await world.Doubts.RaiseAsync(1, Annotator, new(item, await world.ClearanceAsync(item), Term), Token);

        Assert.Equal((GlossaryDoubtOutcome.NotRaised, 0L), (outcome, await world.AsSuperuserInDomainAsync(1, Kept)));
    }

    // The row by hand with its number, its step, who writes it and another person who is active.
    private static async Task<(string Table, string Insert, string Step, long Author, long Another)> RowAsync(ContentWorld world, string table) => table switch
    {
        "glossary_entry" => (table, Sealed(table, "term, meaning, usage_context, example", 4, "written_by"), "glossary_entry_written", Curator, Annotator),
        "criterion_decision" => (table, Sealed(table, "question, decision, rationale", 3, "decided_by"), "criterion_decided", Curator, Annotator),
        _ => (table, $"INSERT INTO content.glossary_doubt (domain_id, item_id, term, dek_epoch, dek_wrapped, raised_by) VALUES (1, {await world.AssignedItemAsync()}, '\\x01', 1, '\\x01', {Annotator}) "
            + "RETURNING currval('content.glossary_doubt_id_seq') AS id", "glossary_doubt_raised", Annotator, Curator),
    };

    private static string Sealed(string table, string columns, int texts, string author) =>
        $"INSERT INTO content.{table} (domain_id, {columns}, dek_epoch, dek_wrapped, {author}) VALUES (1, {string.Concat(Enumerable.Repeat("'\\x01', ", texts))}1, '\\x01', {Curator}) RETURNING id";

    private static string EventOf((string Table, string Insert, string Step, long Author, long Another) row, long person, string number) =>
        $"INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason) SELECT {person}, false, '{row.Table}', {number}, '{row.Step}', 'administrative_act'";

    private static async Task<string> RefusalAsync(ContentWorld world, (string Table, string Insert, string Step, long Author, long Another) row, string afterIt)
    {
        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.InDomainAfterAsync(
            $"SELECT set_config('app.actor', 'person:{row.Author}', true)", 1, $"WITH written AS ({row.Insert}) {afterIt}"));
        return refused.SqlState;
    }
}
