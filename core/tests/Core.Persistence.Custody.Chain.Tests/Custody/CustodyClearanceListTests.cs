using Core.Persistence.Custody;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Custody;

/// <summary>
/// The migration 202611261606-item-cleared-custody: the server takes the step item_cleared, the access of the clearance to an item, only about an item, written by the system, read
/// as the reason and with no reference, and refuses every event of the step with another shape.
/// </summary>
[Trait("Category", "Database")]
public sealed class CustodyClearanceListTests : IClassFixture<CustodyDatabase>
{
    private const string Insert = "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, corrects, reference) VALUES (";
    private const string Shape = "custody_event_clearance_shape";

    private readonly CustodyDatabase database;

    public CustodyClearanceListTests(CustodyDatabase database)
    {
        this.database = database;
    }

    [DatabaseFact]
    public async Task TheClearanceOfAnItemBySystemIsTakenAndTheFactoryWritesItsShape()
    {
        await database.RunAsOwnerAsync(Row("NULL, true, 'item_text', 16001, 'item_cleared', 'content_read', NULL, NULL"));
        var appended = await (await database.ChainAsync()).AppendAsync(CustodyEvent.ItemCleared(16002), TestContext.Current.CancellationToken);

        Assert.Equal(
            (CustodyOutcome.Appended, 2L),
            (appended.Outcome, await database.CountAsOwnerAsync(
                "SELECT count(*) FROM public.custody_event WHERE step = 'item_cleared' AND item_id IN (16001, 16002) AND actor_system AND actor_person_id IS NULL "
                + "AND item_kind = 'item_text' AND reason = 'content_read' AND reference IS NULL")));
    }

    [DatabaseTheory]
    [InlineData("NULL, true, 'person', 16003, 'item_cleared', 'content_read', NULL, NULL")]
    [InlineData("NULL, true, 'item_text', 16004, 'item_cleared', 'administrative_act', NULL, NULL")]
    [InlineData("NULL, true, 'item_text', 16005, 'item_cleared', 'content_read', NULL, 'zqx-1'")]
    public async Task TheClearanceHasTheShapeOfAnItemReadByTheSystemWithNoReferenceAndNoOther(string values)
    {
        var refused = await database.RefusedToOwnerAsync(Row(values));

        Assert.Equal((PostgresErrorCodes.CheckViolation, Shape), (refused.SqlState, refused.ConstraintName));
    }

    [DatabaseFact]
    public async Task TheClearanceByAPersonIsRefused()
    {
        var person = await database.PersonAsync(active: true);

        var refused = await database.RefusedToOwnerAsync(Row($"{person}, false, 'item_text', 16006, 'item_cleared', 'content_read', NULL, NULL"));

        Assert.Equal((PostgresErrorCodes.CheckViolation, Shape), (refused.SqlState, refused.ConstraintName));
    }

    private static string Row(string values) => Insert + values + ")";
}
