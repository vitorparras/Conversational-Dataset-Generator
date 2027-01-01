using System.Diagnostics.CodeAnalysis;
using Core.Persistence.Content;
using Core.Persistence.Content.Criteria;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Content.Glossary;
using Core.Persistence.Content.Writing;
using Core.Persistence.Migrations;
using Core.Persistence.Tests.Content;

namespace Core.Persistence.Tests.Fixtures;

/// <summary>
/// A database whose first domain held two entries of the glossary, two doubts and two decisions of criterion before they had an event, brought up to date, and written in by the flows of the system from
/// there on: a decision, two entries and two doubts, one of them answered, and the item of the first doubt of before emptied. It also holds rows in every table of the system the chain says nothing
/// about: the markers and the maps the items came with, an origin and an occurrence repeated. The second domain never held a glossary.
/// </summary>
[SuppressMessage("Design", "CA1515", Justification = "xunit builds the class fixture and the public test classes take it in their constructors.")]
public sealed class RestoredGlossarySource : IAsyncLifetime
{
    private const long Annotator = 1;
    private const long Curator = 3;
    private const string Term = "zqx-termo";

    private FidelityWorld? world;

    internal FidelityWorld World => world ?? throw new InvalidOperationException("The source was not started.");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        world = await FidelityWorld.CreateAsync(before: "202701011600-glossary-criterion-event");
        await world.RunAsOwnerAsync(["INSERT INTO public.person (name, function_name) VALUES ('zqx-curadora', 'Curadoria do acervo')", .. SeededGrants.FollowingTheRegistry]);
        List<long> items = [];
        foreach (var word in new[] { "um", "dois", "tres" })
        {
            items.Add(await world.Writer.AddPseudonymizedItemAsync(
                1, ItemTexts.PseudonymizedItem($"texto bruto {word} zqx", $"texto sanitizado {word} zqx", $"texto pseudonimizado {word} zqx"), Token));
        }

        await world.RunAsSuperuserAsync(WrittenBefore(items[0], items[1]));
        Assert.Equal(MigrationOutcome.Applied, (await world.MigrateAsync(EmbeddedMigrations.Load())).Outcome);

        await WriteAsync(items[1], items[2]);
        var emptying = new ItemEmptying(ContentActor.Person(Curator), 1, items[0], EmptyingMotive.ContractRequirement, "PROT-2026/0042");
        Assert.Equal(EmptyingOutcome.Emptied, (await new ContentEmptier(world.DataSource).EmptyAsync(emptying, Token)).Outcome);
        await world.RunAsSuperuserAsync(OfTheSystem(items[1]));
    }

    public async ValueTask DisposeAsync()
    {
        if (world is not null)
        {
            await world.DisposeAsync();
        }
    }

    // As the superuser with no domain declared, which the guards of the writings let by.
    private static string WrittenBefore(long first, long second) =>
        "BEGIN; SET LOCAL session_replication_role = replica; "
        + "INSERT INTO content.criterion_decision (domain_id, question, decision, rationale, dek_epoch, dek_wrapped, decided_by) "
        + $"SELECT 1, '\\xa1', '\\xa2', '\\xa3', 1, '\\xc3', {Curator} FROM generate_series(1, 2); "
        + "INSERT INTO content.glossary_entry (domain_id, term, meaning, usage_context, example, dek_epoch, dek_wrapped, written_by, state) "
        + $"SELECT 1, '\\xa1', '\\xa2', '\\xa3', '\\xa4', 1, '\\xc3', {Curator}, 'holds' FROM generate_series(1, 2); "
        + "INSERT INTO content.glossary_doubt (domain_id, item_id, term, dek_epoch, dek_wrapped, raised_by, answered_by) "
        + $"VALUES (1, {first}, '\\xa1', 1, '\\xc3', {Annotator}, NULL), (1, {second}, '\\xa1', 1, '\\xc3', {Annotator}, 1); COMMIT";

    private static string OfTheSystem(long item) =>
        "BEGIN; SET LOCAL session_replication_role = replica; "
        + "ALTER TABLE content.replication_occurrence DISABLE TRIGGER content_needs_open_batch; ALTER TABLE content.replication_mark DISABLE TRIGGER content_needs_open_batch; "
        + $"INSERT INTO content.batch_origin (domain_id, batch_id, origin, dek_epoch, dek_wrapped) SELECT 1, batch_id, '\\xa1', 1, '\\xc3' FROM content.item_text WHERE id = {item}; "
        + "INSERT INTO content.replication_occurrence (domain_id, batch_id, item_id, message_position, text_digest, sender_digest, text_length, said_at) "
        + $"SELECT 1, batch_id, id, v.position, repeat('a', 64), repeat(v.sender, 64), 40, now() FROM content.item_text, (VALUES (0, 'b'), (1, 'c')) v (position, sender) WHERE id = {item}; "
        + "INSERT INTO content.replication_mark (domain_id, batch_id, item_id, message_position, first_item_id, first_message_position) "
        + $"SELECT 1, batch_id, id, 1, id, 0 FROM content.item_text WHERE id = {item}; "
        + "ALTER TABLE content.replication_occurrence ENABLE ALWAYS TRIGGER content_needs_open_batch; ALTER TABLE content.replication_mark ENABLE ALWAYS TRIGGER content_needs_open_batch; COMMIT";

    // The third decision; the third doubt, open, and the fourth, answered by the third entry; and a fourth entry that answers nothing.
    private async Task WriteAsync(long open, long answered)
    {
        Assert.Equal(CriterionOutcome.Recorded, await World.Criteria.RecordAsync(1, Curator, new("zqx-pergunta", "zqx-decisao", "zqx-razao"), Token));
        await World.AssignAsync(1);
        var annotations = new Annotations(World.DataSource, TimeProvider.System, SeededAnnotations.Alike);
        foreach (var item in new[] { open, answered })
        {
            var clearance = Assert.NotNull(await annotations.ClearanceOfAsync(Annotator, 1, item, Token));
            Assert.Equal(GlossaryDoubtOutcome.Raised, await World.Doubts.RaiseAsync(1, Annotator, new(item, clearance, Term), Token));
        }

        foreach (var (meaning, answers) in new (string, long[])[] { ("zqx-sentido", [4]), ("zqx-outro-sentido", []) })
        {
            var draft = new GlossaryDraft(Term, meaning, "zqx-contexto", "zqx-exemplo") { Answers = answers };
            Assert.Equal(GlossaryOutcome.Recorded, (await World.Glossary.RecordAsync(1, Curator, draft, Token)).Outcome);
        }
    }
}
