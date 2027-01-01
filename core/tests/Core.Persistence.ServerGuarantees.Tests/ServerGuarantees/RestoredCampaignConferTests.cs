using System.Text.Json.Nodes;
using Core.Persistence.ServerGuarantees.Restore;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.ServerGuarantees;

/// <summary>
/// The load of a restore confers the campaigns, the assignments, the annotations, the divergences, their resolutions, the measurements, the opinions and the examples withheld with the events the chain has
/// of them, and names the table that does not confer, never a value.
/// </summary>
[Trait("Category", "Database")]
public sealed class RestoredCampaignConferTests(RestoredCampaignSource source) : IClassFixture<RestoredCampaignSource>
{
    private const string Campaign = "content.campaign";
    private const string Assignment = "content.assignment";
    private const string Annotation = "content.annotation";
    private const string Divergence = "content.divergence";
    private const string Resolution = "content.resolution";
    private const string Measurement = "content.measurement";
    private const string Opinion = "content.readiness_opinion";
    private const string Withheld = "content.example_withheld";

    // The rows of the copy. Campaigns: the one of the first domain, closed; of the second, one closed and one open. Assignments: the one of before the campaigns; the three of the first person; the three of
    // the second, ended with the grant; in the second domain, the two of the rule, the last one taken by the curator, and the one given back. Annotations: the four of the first domain; the one of the second.
    [DatabaseTheory]
    [InlineData(Campaign, 1, """{"opened_by":5}""")]
    [InlineData(Campaign, 0, """{"closed_by":5}""")]
    [InlineData(Assignment, 1, """{"made_by":5}""")]
    [InlineData(Assignment, 7, """{"made_by":5}""")]
    [InlineData(Assignment, 6, """{"removed_by":5}""")]
    [InlineData(Assignment, 8, """{"removed_by":5}""")]
    [InlineData(Annotation, 4, """{"author_id":3}""")]
    [InlineData(Resolution, 0, """{"arbitrated_by":5}""")]
    [InlineData(Measurement, 0, """{"measured_by":4}""")]
    [InlineData(Opinion, 0, """{"issued_by":4}""")]
    public async Task RowWithAnotherPersonIsRefusedNamingTheTable(string table, int row, string change)
    {
        var refused = await RestoredExportConferTests.LoadedAsync(source.World, copy => Change(copy, table, row, 1, change));

        RestoredExportConferTests.AssertRefused(table, refused);
    }

    // The row is one more, and every event keeps its own, so only the conference of the rows sees it.
    [DatabaseTheory]
    [InlineData(Campaign, """{"id":99}""")]
    [InlineData(Assignment, """{"id":99,"person_id":2,"made_by":5}""")]
    [InlineData(Annotation, """{"id":99}""")]
    [InlineData(Divergence, """{"id":99,"item_id":3}""")]
    [InlineData(Resolution, """{"id":99,"divergence_id":2}""")]
    [InlineData(Measurement, """{"id":99}""")]
    [InlineData(Opinion, """{"id":99}""")]
    [InlineData(Withheld, """{"id":99,"category":"zqx-cat-b"}""")]
    public async Task RowWithoutItsEventIsRefusedNamingTheTable(string table, string change)
    {
        var refused = await RestoredExportConferTests.LoadedAsync(source.World, copy =>
        {
            copy.Rewrite(table, rows => rows.Prepend(rows[0].DeepClone()));
            Change(copy, table, 0, 1, change);
        });

        RestoredExportConferTests.AssertRefused(table, refused);
    }

    // The assignments of one act leave together, since one event tells them all.
    [DatabaseTheory]
    [InlineData(Assignment, 4, 3)]
    [InlineData(Assignment, 9, 1)]
    [InlineData(Annotation, 4, 1)]
    [InlineData(Divergence, 1, 1)]
    [InlineData(Resolution, 0, 1)]
    [InlineData(Measurement, 0, 1)]
    [InlineData(Opinion, 0, 1)]
    [InlineData(Withheld, 0, 1)]
    public async Task EventWithoutItsRowIsRefusedNamingTheTable(string table, int first, int count)
    {
        var refused = await RestoredExportConferTests.LoadedAsync(source.World, copy => copy.Rewrite(table, rows => rows.Where((_, at) => at < first || at >= first + count)));

        RestoredExportConferTests.AssertRefused(table, refused);
    }

    [DatabaseFact]
    public async Task OpeningWithoutItsCampaignIsRefusedNamingTheTable()
    {
        var refused = await RestoredExportConferTests.LoadedAsync(source.World, copy =>
        {
            copy.Rewrite(Campaign, rows => rows.Where(row => (long)row["id"]! != 2));
            copy.Rewrite("content.campaign_person", rows => rows.Where(row => (long)row["campaign_id"]! != 2));
            copy.Rewrite("content.campaign_item", rows => rows.Where(row => (long)row["campaign_id"]! != 2));
        });

        RestoredExportConferTests.AssertRefused(Campaign, refused);
    }

    [DatabaseTheory]
    [InlineData(Campaign, 0, 1, """{"closed_by":null,"closed_at":null,"lacking":null}""")]
    [InlineData(Assignment, 4, 3, """{"removed_at":null}""")]
    public async Task EndingLeftOutOfTheRowIsRefusedNamingTheTable(string table, int first, int count, string change)
    {
        var refused = await RestoredExportConferTests.LoadedAsync(source.World, copy => Change(copy, table, first, count, change));

        RestoredExportConferTests.AssertRefused(table, refused);
    }

    [DatabaseFact]
    public async Task WholeCopyComesBack()
    {
        const string Emptied = "SELECT count(*) FROM content.annotation n JOIN content.item_emptied e ON e.item_id = n.item_id";
        Assert.Equal(2L, await FidelityWorld.InSystemScopeAsync(source.World.DataSource, 1, Emptied));
        const string Subjects = "SELECT string_agg(DISTINCT item_kind || ':' || step, ',' ORDER BY item_kind || ':' || step) FROM public.custody_event WHERE step LIKE 'assignment%'";

        var (result, window) = await RestoredExportConferTests.LoadedAsync(source.World, _ => { });

        Assert.Equal((RestoreOutcome.Restored, string.Empty, "closed:true,opened:-|1"), (result.Outcome, result.Detail, window));
        Assert.Equal(
            ["campaign:assignment_made,domain_grant:assignment_removed,ingestion_batch:assignment_made,item_text:assignment_made,item_text:assignment_removed"], await source.World.OwnerColumnAsync(Subjects));
    }

    [DatabaseFact]
    public async Task SwappedLabelIsNotSeenAndTheThreatModelSaysSo()
    {
        var (result, _) = await RestoredExportConferTests.LoadedAsync(source.World, copy => Change(copy, Annotation, 4, 1, """{"categories":"zqx-cat-b","principal":"zqx-cat-b"}"""));

        Assert.Equal((RestoreOutcome.Restored, string.Empty), (result.Outcome, result.Detail));
        Assert.Contains("**Resta** o conteúdo trocado com o autor e o número iguais", await ThreatModelAsync(), StringComparison.Ordinal);
    }

    internal static async Task<string> ThreatModelAsync()
    {
        var model = Path.Combine("docs", "arquitetura", "023-modelo-de-ameaca.md");
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, model)))
        {
            directory = directory.Parent;
        }

        return await File.ReadAllTextAsync(Path.Combine(directory!.FullName, model), TestContext.Current.CancellationToken);
    }

    internal static void Change(CopyFolder copy, string table, int first, int count, string change) => copy.Rewrite(table, rows =>
    {
        foreach (var row in rows.Skip(first).Take(count))
        {
            foreach (var (column, value) in JsonNode.Parse(change)!.AsObject())
            {
                row[column] = value?.DeepClone();
            }
        }

        return rows;
    });
}
