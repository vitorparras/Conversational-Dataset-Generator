using Core.Persistence.Migrations;
using Core.Persistence.ServerGuarantees.Restore;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.ServerGuarantees;

/// <summary>
/// The load of a restore confers the changes of configuration, the batches, the reports of personal data, the shift of the dates and the emptying of the items with the events the chain has of them, and
/// names the table that does not confer, never a value.
/// </summary>
[Trait("Category", "Database")]
public sealed class RestoredBatchConferTests(RestoredBatchSource source) : IClassFixture<RestoredBatchSource>
{
    private const string Configuration = "public.configuration_change";
    private const string Batch = "content.ingestion_batch";
    private const string Report = "content.personal_data_report";
    private const string Shift = "content.date_shift";
    private const string Item = "content.item_text";

    // The rows of the copy. Batches: in the first domain, the seeded, the open, the accepted and the refused; in the second, the seeded and the one the system rejected. Reports: the rejected, the
    // confirmed and the open. The first item is the emptied one. The shift has no person, and the row of an item does not say who emptied it.
    [DatabaseTheory]
    [InlineData(Configuration, 0, """{"submitted_by":1}""")]
    [InlineData(Batch, 2, """{"opened_by":3}""")]
    [InlineData(Batch, 2, """{"reviewed_by":3}""")]
    [InlineData(Report, 2, """{"reported_by":3}""")]
    [InlineData(Report, 0, """{"decided_by":1}""")]
    [InlineData(Report, 1, """{"decided_by":1}""")]
    public async Task RowWithAnotherPersonIsRefusedNamingTheTable(string table, int row, string change)
    {
        var refused = await ChangedAsync(table, row, change);

        RestoredExportConferTests.AssertRefused(table, refused);
    }

    // The row is one more, and every event keeps its own, so only the conference of the rows sees it. The last is of an item of the open batch.
    [DatabaseTheory]
    [InlineData(Configuration, """{"id":99}""")]
    [InlineData(Batch, """{"id":99}""")]
    [InlineData(Report, """{"id":99}""")]
    [InlineData(Shift, """{"id":99,"domain_id":2}""")]
    [InlineData(Item, """{"id":99,"code":"ZZZZZZZZZZZZZZZZ"}""")]
    [InlineData(Item, """{"id":99,"code":"ZZZZZZZZZZZZZZZZ","batch_id":3}""")]
    public async Task RowWithoutItsEventIsRefusedNamingTheTable(string table, string change)
    {
        var refused = await RestoredExportConferTests.LoadedAsync(source.World, copy =>
        {
            copy.Rewrite(table, rows => rows.Prepend(rows[0].DeepClone()));
            RestoredCampaignConferTests.Change(copy, table, 0, 1, change);
        });

        RestoredExportConferTests.AssertRefused(table, refused);
    }

    [DatabaseTheory]
    [InlineData(Configuration, 0)]
    [InlineData(Batch, 5)]
    [InlineData(Report, 2)]
    [InlineData(Shift, 0)]
    public async Task EventWithoutItsRowIsRefusedNamingTheTable(string table, int row)
    {
        var refused = await RestoredExportConferTests.LoadedAsync(source.World, copy => copy.Rewrite(table, rows => rows.Where((_, at) => at != row)));

        RestoredExportConferTests.AssertRefused(table, refused);
    }

    // Every row that names the item leaves with it, so that no foreign key refuses the copy before the conference.
    [DatabaseFact]
    public async Task EmptiedItemLeftOutOfTheCopyIsRefusedNamingTheTable()
    {
        var refused = await RestoredExportConferTests.LoadedAsync(source.World, copy =>
        {
            copy.Rewrite(Item, rows => rows.Skip(1));
            Assert.All(CopyFolder.Tables, table => copy.Rewrite(table, rows => rows.Where(row => !table.StartsWith("content.", StringComparison.Ordinal) || (long?)row["item_id"] != 1)));
        });

        RestoredExportConferTests.AssertRefused(Item, refused);
    }

    [DatabaseTheory]
    [InlineData(Batch, 2, """{"state":"open","closed_at":null}""")]
    [InlineData(Batch, 2, """{"reviewed_by":null,"reviewed_at":null}""")]
    [InlineData(Report, 0, """{"state":"open","decided_by":null,"decided_at":null}""")]
    [InlineData(Item, 0, """{"emptied_at":null,"raw_text":"\\x01","dek_epoch":1,"dek_wrapped":"\\x01"}""")]
    public async Task EndingLeftOutOfTheRowIsRefusedNamingTheTable(string table, int row, string change)
    {
        var refused = await ChangedAsync(table, row, change);

        RestoredExportConferTests.AssertRefused(table, refused);
    }

    [DatabaseTheory]
    [InlineData(Batch, 2, """{"state":"rejected","motive":"zqx_other"}""")]
    [InlineData(Batch, 5, """{"motive":"zqx_other"}""")]
    [InlineData(Report, 1, """{"state":"rejected"}""")]
    [InlineData(Report, 2, """{"item_id":2}""")]
    public async Task RowThatSaysOtherThanItsEventIsRefusedNamingTheTable(string table, int row, string change)
    {
        var refused = await ChangedAsync(table, row, change);

        RestoredExportConferTests.AssertRefused(table, refused);
    }

    [DatabaseFact]
    public async Task WholeCopyComesBack()
    {
        const string Steps = "SELECT string_agg(DISTINCT step, ',' ORDER BY step) FROM public.custody_event WHERE step IN ('configuration_submitted', 'batch_opened', 'batch_reviewed', 'batch_closed', "
            + "'report_recorded', 'report_confirmed', 'report_rejected', 'date_shift_drawn', 'item_emptied')";

        var (result, window) = await RestoredExportConferTests.LoadedAsync(source.World, _ => { });

        Assert.Equal((RestoreOutcome.Restored, string.Empty, "closed:true,opened:-|1"), (result.Outcome, result.Detail, window));
        Assert.Equal(
            ["batch_closed,batch_opened,batch_reviewed,configuration_submitted,date_shift_drawn,item_emptied,report_confirmed,report_recorded,report_rejected"],
            await source.World.OwnerColumnAsync(Steps));
    }

    [DatabaseFact]
    public async Task ConfigurationOfAnInstallationWithoutDomainComesBack()
    {
        await using var world = await FidelityWorld.CreateAsync(seeded: false);
        await world.RunAsOwnerAsync("INSERT INTO public.person (name, function_name) VALUES ('zqx-admin', 'Administração técnica')");
        await RestoredBatchSource.SubmitAsync(world, 1);

        var (result, _) = await RestoredExportConferTests.LoadedAsync(world, _ => { });

        Assert.Equal((RestoreOutcome.Restored, string.Empty), (result.Outcome, result.Detail));
    }

    // The shift is drawn in a database that has no event for it yet, which then receives every step: nothing tells it from a row put in the copy.
    [DatabaseFact]
    public async Task CopyFromBeforeTheShiftHadItsEventIsRefusedNamingTheTable()
    {
        await using var world = await FidelityWorld.CreateAsync(before: "202612262300-date-shift-drawn-event");
        await world.RunAsSuperuserAsync("INSERT INTO content.date_shift (domain_id, shift, dek_epoch, dek_wrapped) VALUES (1, '\\x0102'::bytea, 1, '\\x0304'::bytea)");
        _ = await world.MigrateAsync(EmbeddedMigrations.Load());

        var refused = await RestoredExportConferTests.LoadedAsync(world, _ => { });

        RestoredExportConferTests.AssertRefused(Shift, refused);
    }

    private Task<(RestoreResult Result, string Window)> ChangedAsync(string table, int row, string change) =>
        RestoredExportConferTests.LoadedAsync(source.World, copy => RestoredCampaignConferTests.Change(copy, table, row, 1, change));
}
