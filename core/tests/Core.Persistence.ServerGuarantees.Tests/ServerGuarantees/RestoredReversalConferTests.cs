using System.Text.Json.Nodes;
using Core.Persistence.ServerGuarantees.Restore;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.ServerGuarantees;

/// <summary>The load of a restore confers each request to reverse a marker, its authorization and its revelation with the event the chain has of it, and names the table that does not confer, never a value.</summary>
[Trait("Category", "Database")]
public sealed class RestoredReversalConferTests(RestoredReversalSource source) : IClassFixture<RestoredReversalSource>
{
    private const string Request = "content.reversal_request";
    private const string Authorization = "content.reversal_authorization";
    private const string Revelation = "content.reversal_revelation";

    // The rows of the copy: the requests revealed, declined, authorized and of the second domain; the authorizations of the first, the third and the fourth; the revelation of the first.
    [DatabaseTheory]
    [InlineData(Request, 0, """{"requested_by":2}""")]
    [InlineData(Request, 1, """{"requested_by":2}""")]
    [InlineData(Request, 3, """{"requested_by":2}""")]
    [InlineData(Authorization, 0, """{"authorized_by":2}""")]
    [InlineData(Authorization, 2, """{"authorized_by":2}""")]
    public async Task RowWithAnotherPersonIsRefusedNamingTheTable(string table, int row, string change)
    {
        var refused = await RestoredExportConferTests.LoadedAsync(source.World, copy => Change(copy, table, row, change));

        RestoredExportConferTests.AssertRefused(table, refused);
    }

    [DatabaseTheory]
    [InlineData(Request, 1, """{"marker":"LUGAR_00000000"}""")]
    [InlineData(Authorization, 1, """{"request_id":2}""")]
    [InlineData(Revelation, 0, """{"authorization_id":2}""")]
    public async Task RowThatPointsElsewhereIsRefusedNamingTheTable(string table, int row, string change)
    {
        var refused = await RestoredExportConferTests.LoadedAsync(source.World, copy => Change(copy, table, row, change));

        RestoredExportConferTests.AssertRefused(table, refused);
    }

    // The row is one more, and every event keeps its own, so only the conference of the rows sees it.
    [DatabaseTheory]
    [InlineData(Request, """{"id":99}""")]
    [InlineData(Authorization, """{"id":99,"request_id":2}""")]
    [InlineData(Revelation, """{"id":99,"authorization_id":2}""")]
    public async Task RowWithoutItsEventIsRefusedNamingTheTable(string table, string change)
    {
        var refused = await RestoredExportConferTests.LoadedAsync(source.World, copy =>
        {
            copy.Rewrite(table, rows => rows.Prepend(rows[0].DeepClone()));
            Change(copy, table, 0, change);
        });

        RestoredExportConferTests.AssertRefused(table, refused);
    }

    [DatabaseTheory]
    [InlineData(Request, 1)]
    [InlineData(Authorization, 1)]
    [InlineData(Authorization, 2)]
    [InlineData(Revelation, 0)]
    public async Task EventWithoutItsRowIsRefusedNamingTheTable(string table, int row)
    {
        var refused = await RestoredExportConferTests.LoadedAsync(source.World, copy => copy.Rewrite(table, rows => rows.Where((_, at) => at != row)));

        RestoredExportConferTests.AssertRefused(table, refused);
    }

    [DatabaseFact]
    public async Task WholeCopyComesBack()
    {
        const string Revealed =
            "SELECT count(*) FROM content.reversal_revelation v JOIN content.reversal_authorization a ON a.id = v.authorization_id JOIN content.reversal_request r ON r.id = a.request_id "
            + "JOIN content.item_emptied e ON e.item_id = r.item_id";
        Assert.Equal(1L, await FidelityWorld.InSystemScopeAsync(source.World.DataSource, 1, Revealed));

        var (result, window) = await RestoredExportConferTests.LoadedAsync(source.World, _ => { });

        Assert.Equal((RestoreOutcome.Restored, string.Empty, "closed:true,opened:-|1"), (result.Outcome, result.Detail, window));
    }

    private static void Change(CopyFolder copy, string table, int row, string change) => copy.Rewrite(table, rows =>
    {
        foreach (var (column, value) in JsonNode.Parse(change)!.AsObject())
        {
            rows[row][column] = value?.DeepClone();
        }

        return rows;
    });
}
