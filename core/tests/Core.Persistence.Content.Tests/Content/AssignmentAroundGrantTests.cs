using Core.Persistence.Content;
using Core.Persistence.Domains;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Ingestion;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// The assignments while what is around them changes: a renewal of the grant keeps every one as it was, and a batch accepted assigns its items to nobody, which only a campaign does.
/// </summary>
[Trait("Category", "Database")]
public sealed class AssignmentAroundGrantTests
{
    private const string EveryAssignment =
        "SELECT string_agg(concat_ws(':', id, person_id, item_id, coalesce(removed_at::text, '-')), ',' ORDER BY id) FROM content.assignment";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task RenewalKeepsTheAssignments()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var items = new[] { await world.ItemAsync(), await world.ItemAsync() };
        foreach (var item in items)
        {
            _ = await world.AssignAsync(item, world.First);
        }

        var curator = ContentActor.Person(world.Curator);
        var (rows, events) = (await world.AsAsync(curator, EveryAssignment), await world.EventsAsync());

        var renewed = await new DomainGrantRegistry(world.Content.DataSource)
            .RenewAsync(world.Curator, "zqx-active", "zqx-domain-a", DateOnly.FromDateTime(DateTime.UtcNow.AddDays(60)), Token);
        _ = await world.Assignments.RemoveExpiredAsync(Token);

        Assert.Equal(DomainGrantOutcome.Renewed, renewed);
        Assert.Equal((rows, string.Join(',', items)), (await world.AsAsync(curator, EveryAssignment), await world.MineAsync(world.First)));
        Assert.Equal(events, await world.EventsAsync());
    }

    [DatabaseFact]
    public async Task AcceptedBatchNoLongerAssigns()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await IngestionWorld.OpenAsync(world);
        _ = await IngestionWorld.AddPseudonymizedItemAsync(world, batch);

        var accepted = await IngestionWorld.AcceptAsync(world, batch);

        Assert.Equal(BatchOutcome.Accepted, accepted.Outcome);
        Assert.Equal(["0"], await world.Database.FirstColumnAsOwnerAsync("SELECT count(*)::text FROM public.custody_event WHERE step = 'assignment_made'"));
        Assert.Equal("0", await world.InDomainAsync(ContentActor.Of(SystemWork.Assignment), IngestionWorld.Domain, "SELECT count(*)::text FROM content.assignment"));
    }
}
