using System.Globalization;
using Core.Persistence.Content;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// The table of the assignments by itself, whoever writes: only who annotates in the domain, only an item of an accepted batch, both of the campaign open, once in force, with its event and by its author; removed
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
            await world.RefusalAsync(curator, Assign(world, item, world.First), BySystem(item, world.First)),
            await world.RefusalAsync(curator, Assign(world, item, world.First).Replace($"{Text(world.Curator)}, c.id", "NULL::bigint, c.id", StringComparison.Ordinal), Event(world, item, world.First)),
            await world.RefusalAsync(curator, Assign(world, item, world.First).Replace($"[{Text(item)}]", $"[{Text(item)}, {Text(other)}]", StringComparison.Ordinal), Event(world, item, world.First)),
        ];
        _ = await world.AsAsync(curator, Assign(world, item, world.First), Event(world, item, world.First));

        Assert.All(refusals, refusal => Assert.Equal(WithoutEvent, refusal));
        Assert.Equal(1L, await CountAsync(world));
    }

    [DatabaseFact]
    public async Task EventOfAnotherActDoesNotServe()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await world.ItemAsync();
        var curator = ContentActor.Person(world.Curator);
        var assign = Assign(world, item, world.First);
        var (ofAnother, elsewhere, right) = (await GrantAsync(world, world.Second, 1), await GrantAsync(world, world.First, 2), await GrantAsync(world, world.First, 1));
        _ = await world.AsAsync(curator, Event(world, item, world.First));

        string[] refusals =
        [
            await world.RefusalAsync(curator, assign),
            await world.RefusalAsync(curator, assign, Event(world, ofAnother, world.First, kind: "domain_grant")),
            await world.RefusalAsync(curator, assign, Event(world, elsewhere, world.First, kind: "domain_grant")),
            await world.RefusalAsync(curator, assign, Event(world, 999, world.First, kind: "ingestion_batch")),
            await world.RefusalAsync(curator, assign, Event(world, 999, world.First, kind: "campaign")),
        ];
        _ = await world.AsAsync(curator, assign, Event(world, right, world.First, kind: "domain_grant"));
        var twice = await world.RefusalAsync(curator, assign, Event(world, item, world.First));

        Assert.All(refusals, refusal => Assert.Equal(WithoutEvent, refusal));
        Assert.Equal(("23505:assignment_in_force", 1L), (twice, await CountAsync(world)));
    }

    [DatabaseFact]
    public async Task AssignmentIsOfTheOpenCampaignOfItsPersonAndItem()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var item = await world.ItemAsync();
        var (_, outside) = await world.MaterialAsync("comment", 1, covered: false);
        await world.Content.Database.RunAsOwnerAsync("INSERT INTO public.person (name, function_name) VALUES ('zqx-fora', 'Anotação')");
        var stranger = await world.Content.PersonAsync("zqx-fora");
        var curator = ContentActor.Person(world.Curator);

        var undrawn = await world.RefusalAsync(
            curator,
            $"INSERT INTO content.assignment (domain_id, person_id, item_id, made_by) VALUES (1, {Text(world.First)}, {Text(item)}, {Text(world.Curator)})",
            Event(world, item, world.First));
        var ofAnotherItem = await world.RefusalAsync(curator, Assign(world, outside[0], world.First), Event(world, outside[0], world.First));
        var ofAnotherPerson = await world.RefusalAsync(curator, Assign(world, item, stranger), Event(world, item, stranger));
        await SeededCampaigns.CloseAsync(world.Content.Database.AppConnectionString, 1);
        var ended = await world.RefusalAsync(curator, Assign(world, item, world.First), Event(world, item, world.First));

        Assert.Equal(
            ["23514:assignment_drawn", "23503:assignment_of_campaign_item", "23503:assignment_of_campaign_person", "CE007:assignment_of_open_campaign"],
            [undrawn, ofAnotherItem, ofAnotherPerson, ended]);
        Assert.Equal(0L, await CountAsync(world));
    }

    [DatabaseFact]
    public async Task FunctionInTheDomainIsTheOneOfTheGrantInForceOfAnActivePerson()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var gone = await world.Content.PersonAsync("zqx-gone");
        var own = await FunctionAsync(world, world.First);
        await world.Content.Database.RunAsOwnerAsync(
            $"UPDATE public.person SET function_name = 'Arbitragem' WHERE id = {Text(world.First)}", $"UPDATE public.person SET function_name = 'Auditoria' WHERE id = {Text(world.Second)}");

        var held = new[] { await FunctionAsync(world, world.First), await FunctionAsync(world, world.Second), await FunctionAsync(world, gone) };
        await SeededGrants.RevokeAsync(world.Content.Database, world.First, "zqx-domain-a");

        Assert.Equal("Anotação", own);
        Assert.Equal(["Anotação", null, null], held);
        Assert.Null(await FunctionAsync(world, world.First));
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
            "TRUNCATE content.assignment", "UPDATE content.assignment SET item_id = item_id + 1", "UPDATE content.assignment SET domain_id = 2", "UPDATE content.assignment SET made_by = NULL",
            "UPDATE content.assignment SET campaign_id = campaign_id + 1", "UPDATE content.assignment SET position = position + 1", "UPDATE content.assignment SET passage = 2",
            "UPDATE content.assignment SET seed = repeat('1', 64)",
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
        Assert.Equal(new WorkTotals(0, 0), await world.Work.TotalsAsync(2, world.Second, Token));
    }

    private static string Text(long id) => id.ToString(CultureInfo.InvariantCulture);

    private static string Assign(AssignmentWorld world, long item, long person) =>
        "INSERT INTO content.assignment (domain_id, person_id, item_id, made_by, campaign_id, position, passage, seed) "
        + $"SELECT 1, {Text(person)}, i.item_id, {Text(world.Curator)}, c.id, 1, 1, c.seed FROM (SELECT * FROM content.campaign ORDER BY id DESC LIMIT 1) c, unnest(ARRAY[{Text(item)}]) AS i (item_id)";

    private static string Event(AssignmentWorld world, long item, long person, string step = "assignment_made", string kind = "item_text") =>
        "INSERT INTO public.custody_event (actor_person_id, item_kind, item_id, step, reason, reference) "
        + $"VALUES ({Text(world.Curator)}, '{kind}', {Text(item)}, '{step}', 'administrative_act', 'pessoa/{Text(person)}')";

    private static string BySystem(long item, long person) =>
        "INSERT INTO public.custody_event (actor_system, item_kind, item_id, step, reason, reference) "
        + $"VALUES (true, 'item_text', {Text(item)}, 'assignment_made', 'administrative_act', 'pessoa/{Text(person)}')";

    private static async Task<long> GrantAsync(AssignmentWorld world, long person, int domain) => long.Parse(
        Assert.Single(await world.Content.Database.FirstColumnAsOwnerAsync($"SELECT id::text FROM public.domain_grant WHERE person_id = {Text(person)} AND domain_id = {Text(domain)}")),
        CultureInfo.InvariantCulture);

    private static async Task<string?> FunctionAsync(AssignmentWorld world, long person) =>
        await world.AsAsync(ContentActor.Of(SystemWork.Assignment), $"SELECT public.function_in({Text(person)}, 1)") as string;

    private static async Task<long> CountAsync(AssignmentWorld world) =>
        (long)(await world.AsAsync(ContentActor.Of(SystemWork.Assignment), "SELECT count(*) FROM content.assignment"))!;

    // A batch accepted never opens again by the system; only the superuser, with the guards of the table set aside, makes the item one of a batch not accepted.
    private static async Task ReopenTheBatchAsync(AssignmentWorld world) => _ = await world.Content.AsSuperuserAsync(
        "ALTER TABLE content.ingestion_batch DISABLE TRIGGER USER; UPDATE content.ingestion_batch SET state = 'open', closed_at = NULL WHERE id = 1; "
        + "ALTER TABLE content.ingestion_batch ENABLE TRIGGER USER");
}
