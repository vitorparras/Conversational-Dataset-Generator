using System.Globalization;
using Core.Persistence.Content;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// The table of the assignments by itself, whoever writes: only who annotates in the domain, only an item of an accepted batch, once in force, with its event and by its author; removed
/// once, never changed nor deleted; and seen by its person, by who curates and by the system.
/// </summary>
[Trait("Category", "Database")]
public sealed class AssignmentTableTests
{
    private const string WithoutEvent = "CE005:";

    private const string WrittenOnce = "CE006:";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task OnlyAnAcceptedItemAndWhoAnnotatesAreAssigned()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await world.ItemAsync();
        var curator = ContentActor.Person(world.Curator);

        string[] refusals =
        [
            await world.RefusalAsync(curator, Assign(world, item, world.Arbiter), Event(world, item, world.Arbiter)),
            await world.RefusalAsync(curator, Assign(world, item, world.Curator), Event(world, item, world.Curator)),
        ];
        await ReopenTheBatchAsync(world);
        var open = await world.RefusalAsync(curator, Assign(world, item, world.First), Event(world, item, world.First));

        Assert.Equal(["CE007:assignment_to_who_annotates", "CE007:assignment_to_who_annotates"], refusals);
        Assert.Equal("CE007:assignment_of_accepted_item", open);
        Assert.Equal(0L, await CountAsync(world));
    }

    [DatabaseFact]
    public async Task AssignmentWithoutItsEventIsRefused()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var (item, other) = (await world.ItemAsync(), await world.ItemAsync());
        var curator = ContentActor.Person(world.Curator);

        string[] refusals =
        [
            await world.RefusalAsync(curator, Assign(world, item, world.First)),
            await world.RefusalAsync(curator, Assign(world, item, world.First), Event(world, other, world.First)),
            await world.RefusalAsync(curator, Assign(world, item, world.First), Event(world, item, world.Second)),
            await world.RefusalAsync(curator, Assign(world, item, world.First), Event(world, item, world.First, "assignment_removed")),
            await world.RefusalAsync(ContentActor.Person(world.Second), Assign(world, item, world.First), Event(world, item, world.First)),
            await world.RefusalAsync(ContentActor.Of(SystemWork.Assignment), Assign(world, item, world.First), Event(world, item, world.First)),
        ];
        _ = await world.AsAsync(curator, Assign(world, item, world.First), Event(world, item, world.First));

        Assert.All(refusals, refusal => Assert.Equal(WithoutEvent, refusal));
        Assert.Equal(1L, await CountAsync(world));
    }

    [DatabaseFact]
    public async Task RemovalNeedsItsEventAndHappensOnce()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await world.ItemAsync();
        var curator = ContentActor.Person(world.Curator);
        _ = await world.AssignAsync(item, world.First);
        var remove = $"UPDATE content.assignment SET removed_by = {Text(world.Curator)}";

        var alone = await world.RefusalAsync(curator, remove);
        _ = await world.AsAsync(curator, remove, Event(world, item, world.First, "assignment_removed"));
        var again = await world.RefusalAsync(curator, remove, Event(world, item, world.First, "assignment_removed"));
        var back = await world.AssignAsync(item, world.First);

        Assert.Equal((WithoutEvent, WrittenOnce), (alone, again));
        Assert.Equal(AssignmentOutcome.Assigned, back.Outcome);
        const string Rows = "SELECT string_agg((removed_at IS NULL)::text || ':' || coalesce(removed_by::text, '-'), ',' ORDER BY id) FROM content.assignment";
        Assert.Equal($"false:{Text(world.Curator)},true:-", await world.AsAsync(curator, Rows));
    }

    [DatabaseFact]
    public async Task AssignmentIsNeverChangedNorDeleted()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await world.ItemAsync();
        _ = await world.AssignAsync(item, world.First);
        var curator = ContentActor.Person(world.Curator);
        string[] statements =
        [
            $"UPDATE content.assignment SET person_id = {Text(world.Second)}", "UPDATE content.assignment SET made_at = now() - interval '1 day'", "DELETE FROM content.assignment",
            "TRUNCATE content.assignment",
        ];

        var byOwner = new List<string>();
        var byApplication = new List<string>();
        foreach (var statement in statements)
        {
            byOwner.Add((await Assert.ThrowsAsync<PostgresException>(() => world.Content.OwnerInDomainAsync(1, statement))).SqlState);
            byApplication.Add((await world.RefusalAsync(curator, statement))[..5]);
        }

        Assert.All(byOwner, state => Assert.Equal("CE006", state));
        Assert.All(byApplication, state => Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, state));
        Assert.Equal(($"{item}", 1L), (await world.MineAsync(world.First), await CountAsync(world)));
    }

    [DatabaseFact]
    public async Task AssignmentOfAnotherIsInvisible()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await world.ItemAsync();
        _ = await world.AssignAsync(item, world.Second);
        const string Count = "SELECT count(*) FROM content.assignment";

        var seen = new[]
        {
            await world.AsAsync(ContentActor.Person(world.First), Count), await world.AsAsync(ContentActor.Person(world.Arbiter), Count),
            await world.AsAsync(ContentActor.Person(world.Second), Count), await world.AsAsync(ContentActor.Person(world.Curator), Count),
            await world.AsAsync(ContentActor.Of(SystemWork.Assignment), Count),
        };

        Assert.Equal([0L, 0L, 1L, 1L, 1L], seen.Cast<long>());
        Assert.Empty(await world.Assignments.MineAsync(2, world.Second, after: 0, limit: 50, Token));
    }

    private static string Text(long id) => id.ToString(CultureInfo.InvariantCulture);

    private static string Assign(AssignmentWorld world, long item, long person) =>
        $"INSERT INTO content.assignment (domain_id, person_id, item_id, made_by) VALUES (1, {Text(person)}, {Text(item)}, {Text(world.Curator)})";

    private static string Event(AssignmentWorld world, long item, long person, string step = "assignment_made") =>
        "INSERT INTO public.custody_event (actor_person_id, item_kind, item_id, step, reason, reference) "
        + $"VALUES ({Text(world.Curator)}, 'item_text', {Text(item)}, '{step}', 'administrative_act', 'pessoa/{Text(person)}')";

    private static async Task<long> CountAsync(AssignmentWorld world) =>
        (long)(await world.AsAsync(ContentActor.Of(SystemWork.Assignment), "SELECT count(*) FROM content.assignment"))!;

    // A batch accepted never opens again by the system; only the superuser, with the guards of the table set aside, makes the item one of a batch not accepted.
    private static async Task ReopenTheBatchAsync(AssignmentWorld world) => _ = await world.Content.AsSuperuserAsync(
        "ALTER TABLE content.ingestion_batch DISABLE TRIGGER USER; UPDATE content.ingestion_batch SET state = 'open', closed_at = NULL WHERE id = 1; "
        + "ALTER TABLE content.ingestion_batch ENABLE TRIGGER USER");
}
