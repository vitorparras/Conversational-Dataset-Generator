using Core.Persistence.Content;
using Core.Persistence.Content.Glossary;
using Core.Persistence.Content.Rerun;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Glossary;

/// <summary>
/// The doubts about a term: who annotates raises one on a word of an item assigned to them, only the curation of the domain reads it, the entry that answers it closes it, and the word goes
/// with its key when the text it was cut from changes.
/// </summary>
[Trait("Category", "Database")]
public sealed class GlossaryDoubtsTests : IClassFixture<RerunDatabase>
{
    private const string Term = "zqx-termo";

    // How many doubts there are, and how many still hold the term, the epoch and the key.
    private const string Held = "SELECT pg_catalog.concat_ws(':', count(*), count(term), count(dek_epoch), count(dek_wrapped)) FROM content.glossary_doubt";
    private const string Columns =
        "SELECT pg_catalog.string_agg(attname, ',' ORDER BY attnum) FROM pg_catalog.pg_attribute WHERE attrelid = 'content.glossary_doubt'::regclass AND attnum > 0 AND NOT attisdropped";

    private readonly RerunDatabase database;

    public GlossaryDoubtsTests(RerunDatabase database)
    {
        this.database = database;
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task DoubtCarriesTermAndItemOnly()
    {
        var rerun = await database.CaseAsync();
        var item = await ItemAsync(rerun);
        var before = DateTimeOffset.UtcNow.AddMinutes(-5);

        await RaisedAsync(rerun, item, Term);

        var doubt = Assert.Single(await OpenAsync(rerun));
        var record = Assert.Single(doubt.Records);
        Assert.Equal((Term, item), (doubt.Term, record.ItemId));
        Assert.InRange(record.RaisedAt, before, DateTimeOffset.UtcNow.AddMinutes(5));
        Assert.Equal("id,domain_id,item_id,term,dek_epoch,dek_wrapped,raised_by,raised_at,answered_by", await AsCuratorAsync(rerun, Columns));
    }

    [DatabaseFact]
    public async Task DoubtOfAnotherDomainIsInvisible()
    {
        var (rerun, other) = (await database.CaseAsync(), await database.CaseAsync());
        var item = await ItemAsync(rerun);
        await RaisedAsync(rerun, item, Term);

        var fromTheOther = await other.Doubts.RaiseAsync(other.DomainId, await other.AnnotatorAsync(), new(item, await ClearanceAsync(rerun, item), Term), Token);

        Assert.Equal(GlossaryDoubtOutcome.ItemNotFound, fromTheOther);
        Assert.Empty(await OpenAsync(other));
        Assert.Equal(("0:0:0:0", "1:1:1:1"), (await AsCuratorAsync(other, Held), await AsCuratorAsync(rerun, Held)));
    }

    [DatabaseFact]
    public async Task EntryFromADoubtClosesIt()
    {
        var rerun = await database.CaseAsync();
        var item = await ItemAsync(rerun);
        foreach (var term in new[] { "zqx-outro", Term, "ZQX-Termo" })
        {
            await RaisedAsync(rerun, item, term);
        }

        var asked = (await OpenAsync(rerun))[0];
        await RecordedAsync(rerun, [.. asked.Records.Select(record => record.Id)]);

        Assert.Equal(("ZQX-Termo", 2), (asked.Term, asked.Records.Count));
        Assert.Equal("zqx-outro", Assert.Single(await OpenAsync(rerun)).Term);
        Assert.Equal(
            "false,true,true",
            await AsCuratorAsync(rerun, "SELECT pg_catalog.string_agg((answered_by IS NOT DISTINCT FROM (SELECT id FROM content.glossary_entry))::text, ',' ORDER BY id) FROM content.glossary_doubt"));
    }

    [DatabaseFact]
    public async Task EntryOfTheSameTermClosesNoDoubtByItself()
    {
        var rerun = await database.CaseAsync();
        await RaisedAsync(rerun, await ItemAsync(rerun), Term);

        await RecordedAsync(rerun, []);

        Assert.Equal(Term, Assert.Single(await OpenAsync(rerun)).Term);
    }

    [DatabaseFact]
    public async Task TermAskedAgainAppearsOnceWithItsRecordsTheNewestFirst()
    {
        var rerun = await database.CaseAsync();
        var (first, second) = (await ItemAsync(rerun), await ItemAsync(rerun));
        await RaisedAsync(rerun, first, Term);
        await RaisedAsync(rerun, second, Term);
        await RaisedAsync(rerun, first, "zqx-outro");

        var open = await OpenAsync(rerun);

        Assert.Equal(["zqx-outro", Term], open.Select(doubt => doubt.Term));
        Assert.Equal([second, first], open[1].Records.Select(record => record.ItemId));
    }

    [DatabaseFact]
    public async Task WhoAnnotatesReadsNoDoubt()
    {
        var rerun = await database.CaseAsync();
        await RaisedAsync(rerun, await ItemAsync(rerun), Term);

        var read = await rerun.Doubts.ReadOpenAsync(ContentActor.Person(await rerun.AnnotatorAsync()), rerun.DomainId, Token);

        Assert.NotNull(read);
        Assert.Empty(read);
    }

    [DatabaseFact]
    public async Task ItemNotAssignedTakesNoDoubt()
    {
        var rerun = await database.CaseAsync();
        var item = Assert.NotNull((await rerun.PseudonymizedAsync(PseudonymizedTexts.Holding(PseudonymizedTexts.Draw(1)))).ItemId);

        var refused = await rerun.Doubts.RaiseAsync(rerun.DomainId, await rerun.AnnotatorAsync(), new(item, 1, Term), Token);

        Assert.Equal((GlossaryDoubtOutcome.ItemNotFound, "0:0:0:0"), (refused, await AsCuratorAsync(rerun, Held)));
    }

    [DatabaseFact]
    public async Task EmptiedItemTakesTheTermAndTheKeyOfItsDoubts()
    {
        var rerun = await database.CaseAsync();
        var (emptied, kept) = (await ItemAsync(rerun), await ItemAsync(rerun));
        await RaisedAsync(rerun, emptied, Term);
        await RaisedAsync(rerun, kept, "zqx-outro");

        await rerun.EmptyAsync(emptied);

        Assert.Equal("zqx-outro", Assert.Single(await OpenAsync(rerun)).Term);
        Assert.Equal("2:1:1:1", await AsCuratorAsync(rerun, Held));
    }

    [DatabaseFact]
    public async Task TextWrittenAgainTakesTheTermAndTheKeyOfItsDoubtsAndLeavesTheEntry()
    {
        var rerun = await database.CaseAsync();
        var item = await ItemAsync(rerun);
        await RaisedAsync(rerun, item, "zqx-respondido");
        await RecordedAsync(rerun, [.. Assert.Single(await OpenAsync(rerun)).Records.Select(record => record.Id)]);
        await RaisedAsync(rerun, item, Term);

        await ChangeTextAsync(rerun);

        Assert.Empty(await OpenAsync(rerun));
        Assert.Equal("2:0:0:0", await AsCuratorAsync(rerun, Held));
        var entries = await rerun.Glossary.ReadAsync(await CuratorAsync(rerun), rerun.DomainId, Token);
        Assert.NotNull(entries);
        Assert.Equal(Term, Assert.Single(entries).Term);
    }

    [DatabaseFact]
    public async Task WordCutFromTheTextAsItWasRaisesNoDoubt()
    {
        var rerun = await database.CaseAsync();
        var item = await ItemAsync(rerun);
        var before = await ClearanceAsync(rerun, item);
        await ChangeTextAsync(rerun);

        var refused = await rerun.Doubts.RaiseAsync(rerun.DomainId, await rerun.AnnotatorAsync(), new(item, before, Term), Token);

        Assert.Equal((GlossaryDoubtOutcome.TextChanged, "0:0:0:0"), (refused, await AsCuratorAsync(rerun, Held)));
    }

    [DatabaseFact]
    public async Task TextEmptiedWhileTheDoubtIsRaisedKeepsNoTerm()
    {
        var rerun = await database.CaseAsync();
        var item = await ItemAsync(rerun);
        var person = await rerun.AnnotatorAsync();

        var raised = await CustodyTransaction.AppendAfterAsync(
            rerun.Application,
            async scope =>
            {
                await ContentTransaction.DeclareInScopeAsync(scope, ContentActor.Person(person), rerun.DomainId, Token);
                await using var clearance = scope.CreateCommand(ContentQueries.ReadItemClearance);
                _ = clearance.Parameters.AddWithValue("id", item);
                Assert.NotNull(await clearance.ExecuteScalarAsync(Token));
                await rerun.EmptyAsync(item);
                await using var insert = scope.CreateCommand(
                    "INSERT INTO content.glossary_doubt (domain_id, item_id, term, dek_epoch, dek_wrapped, raised_by) VALUES (@domain, @item, '\\x01', 1, '\\x01', @person) "
                    + "RETURNING currval('content.glossary_doubt_id_seq')");
                _ = insert.Parameters.AddWithValue("domain", rerun.DomainId);
                _ = insert.Parameters.AddWithValue("item", item);
                _ = insert.Parameters.AddWithValue("person", person);
                return CustodyEvent.GlossaryDoubtRaised(person, (long)(await insert.ExecuteScalarAsync(Token))!);
            },
            Token);

        Assert.Equal((CustodyOutcome.Conflict, "0:0:0:0"), (raised?.Outcome, await AsCuratorAsync(rerun, Held)));
    }

    /// <summary>An item of the domain, assigned to who annotates in it.</summary>
    private static async Task<long> ItemAsync(RerunCase rerun)
    {
        var item = Assert.NotNull((await rerun.PseudonymizedAsync(PseudonymizedTexts.Holding(PseudonymizedTexts.Draw(1)))).ItemId);
        await rerun.AssignAsync();
        return item;
    }

    private static async Task RaisedAsync(RerunCase rerun, long item, string term) =>
        Assert.Equal(
            GlossaryDoubtOutcome.Raised,
            await rerun.Doubts.RaiseAsync(rerun.DomainId, await rerun.AnnotatorAsync(), new(item, await ClearanceAsync(rerun, item), term), Token));

    private static async Task RecordedAsync(RerunCase rerun, long[] answers)
    {
        var draft = new GlossaryDraft(Term, "zqx-sentido", "zqx-contexto", "zqx-exemplo") { Answers = answers };
        Assert.Equal(GlossaryOutcome.Recorded, (await rerun.Glossary.RecordAsync(rerun.DomainId, await rerun.CuratorAsync(), draft, Token)).Outcome);
    }

    private static async Task<IReadOnlyList<GlossaryDoubt>> OpenAsync(RerunCase rerun)
    {
        var open = await rerun.Doubts.ReadOpenAsync(await CuratorAsync(rerun), rerun.DomainId, Token);
        Assert.NotNull(open);
        return open;
    }

    private static async Task<ContentActor> CuratorAsync(RerunCase rerun) => ContentActor.Person(await rerun.CuratorAsync());

    private static async Task<long> ClearanceAsync(RerunCase rerun, long item) =>
        Assert.NotNull(await new Annotations(rerun.Application, TimeProvider.System, SeededAnnotations.Alike).ClearanceOfAsync(await rerun.AnnotatorAsync(), rerun.DomainId, item, Token));

    /// <summary>Reruns the sanitization of the item of the case with another marker, so that its pseudonymized text is another.</summary>
    private static async Task ChangeTextAsync(RerunCase rerun)
    {
        _ = await rerun.RequestAsync();
        var marker = PseudonymizedTexts.Draw(1);
        var changed = PseudonymizedTexts.Holding(marker);
        var result = await rerun.Resanitizer.ResanitizeAsync(
            await rerun.TakenAsync(),
            source => RerunCase.Rerunning("texto sanitizado de novo zqx")(source) with { Pseudonymized = PseudonymizedTexts.PseudonymizedOf(marker), Map = changed.Map },
            Token);
        Assert.Equal(RerunOutcome.Replaced, result.Outcome);
    }

    private static async Task<string?> AsCuratorAsync(RerunCase rerun, string statement)
    {
        await using var transaction = await ContentTransaction.BeginAsync(rerun.Application, await CuratorAsync(rerun), rerun.DomainId, Token);
        await using var command = transaction.CreateCommand(statement);
        return (string?)await command.ExecuteScalarAsync(Token);
    }
}
