using Core.Persistence.Custody.Verification;
using Core.Persistence.ServerGuarantees.Restore;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.ServerGuarantees;

/// <summary>
/// The load of a restore confers the entries of the glossary, the doubts and the decisions of criterion with the events the chain has of them, and the ones of before the events with the event that
/// counted them; it names the table that does not confer, never a value.
/// </summary>
[Trait("Category", "Database")]
public sealed class RestoredGlossaryConferTests(RestoredGlossarySource source) : IClassFixture<RestoredGlossarySource>
{
    private const string Criterion = "content.criterion_decision";
    private const string Entry = "content.glossary_entry";
    private const string Doubt = "content.glossary_doubt";

    // The rows of the copy, by number: of each table the first two are of before the events; of the decisions the third is not, and of the entries and of the doubts the third and the fourth.
    [DatabaseTheory]
    [InlineData(Criterion, """{"decided_by":1}""")]
    [InlineData(Entry, """{"written_by":1}""")]
    [InlineData(Doubt, """{"raised_by":3}""")]
    public async Task RowWithAnotherPersonIsRefusedNamingTheTable(string table, string change)
    {
        var refused = await RestoredExportConferTests.LoadedAsync(source.World, copy => RestoredCampaignConferTests.Change(copy, table, 2, 1, change));

        RestoredExportConferTests.AssertRefused(table, refused);
    }

    // The number 99 comes after the ones counted, and the number 0 is among them: a row more of the ones that have an event, and one more of the ones of before.
    [DatabaseTheory]
    [InlineData(Criterion, 99)]
    [InlineData(Entry, 99)]
    [InlineData(Doubt, 99)]
    [InlineData(Criterion, 0)]
    [InlineData(Entry, 0)]
    [InlineData(Doubt, 0)]
    public async Task RowMoreIsRefusedNamingTheTable(string table, int number)
    {
        var refused = await RestoredExportConferTests.LoadedAsync(source.World, copy =>
        {
            copy.Rewrite(table, rows => rows.Prepend(rows[0].DeepClone()));
            RestoredCampaignConferTests.Change(copy, table, 0, 1, $$"""{"id":{{number}}}""");
        });

        RestoredExportConferTests.AssertRefused(table, refused);
    }

    [DatabaseTheory]
    [InlineData(Criterion, 2)]
    [InlineData(Entry, 3)]
    [InlineData(Doubt, 2)]
    [InlineData(Criterion, 1)]
    [InlineData(Entry, 1)]
    [InlineData(Doubt, 1)]
    public async Task RowLessIsRefusedNamingTheTable(string table, int row)
    {
        var refused = await RestoredExportConferTests.LoadedAsync(source.World, copy => copy.Rewrite(table, rows => rows.Where((_, at) => at != row)));

        RestoredExportConferTests.AssertRefused(table, refused);
    }

    [DatabaseFact]
    public async Task WholeCopyComesBackWithTheRowsOfBeforeAndTheItemEmptied()
    {
        const string Doubts = "SELECT string_agg(concat_ws(':', id, term IS NOT NULL, answered_by), ',' ORDER BY id) FROM content.glossary_doubt";
        Assert.Equal("1:f,2:t:1,3:t,4:t:3", await FidelityWorld.InSystemScopeAsync(source.World.DataSource, 1, Doubts));

        var (result, window) = await RestoredExportConferTests.LoadedAsync(source.World, _ => { });

        Assert.Equal((RestoreOutcome.Restored, string.Empty, "closed:true,opened:-|1"), (result.Outcome, result.Detail, window));
    }

    [DatabaseFact]
    public async Task RowsOfBeforeAreCountedOnlyInTheDomainThatHeldThemAndTheChainStaysWhole()
    {
        const string Counted = "SELECT concat_ws(':', item_kind, item_id, step, reason, actor_system, reference) FROM public.custody_event WHERE step LIKE '%\\_counted' ORDER BY step";

        Assert.Equal(
            [
                "domain:1:criterion_decision_counted:administrative_act:t:2/2", "domain:1:glossary_doubt_counted:administrative_act:t:2/2",
                "domain:1:glossary_entry_counted:administrative_act:t:2/2",
            ],
            await source.World.OwnerColumnAsync(Counted));
        Assert.True((await new CustodyVerifier(source.World.DataSource, TimeProvider.System).VerifyAsync(TestContext.Current.CancellationToken)).Passed);
    }

    [DatabaseFact]
    public async Task RowOfBeforeAlteredIsNotSeenAndTheThreatModelSaysSo()
    {
        var (result, _) = await RestoredExportConferTests.LoadedAsync(source.World, copy => RestoredCampaignConferTests.Change(copy, Entry, 1, 1, """{"written_by":1,"meaning":"\\xb2"}"""));

        Assert.Equal((RestoreOutcome.Restored, string.Empty), (result.Outcome, result.Detail));
        Assert.Contains("uma linha antiga alterada, ou trocada por outra com a contagem igual, não é vista", await RestoredCampaignConferTests.ThreatModelAsync(), StringComparison.Ordinal);
    }

    // The chain has no event of these, and what holds them is the reference to the item or to the batch they came from.
    [DatabaseTheory]
    [InlineData("content.batch_origin", "batch_id")]
    [InlineData("content.item_marker", "item_id")]
    [InlineData("content.reversal_map", "item_id")]
    [InlineData("content.replication_occurrence", "item_id")]
    [InlineData("content.replication_mark", "item_id")]
    public async Task RowOfTheSystemWithoutWhatItCameFromIsRefusedNamingTheTable(string table, string origin)
    {
        var (result, _) = await RestoredExportConferTests.LoadedAsync(source.World, copy => RestoredCampaignConferTests.Change(copy, table, 0, 1, $$"""{"{{origin}}":999}"""));

        Assert.Equal((RestoreOutcome.RowsRefused, $"o banco recusou a tabela {table}"), (result.Outcome, result.Detail));
    }
}
