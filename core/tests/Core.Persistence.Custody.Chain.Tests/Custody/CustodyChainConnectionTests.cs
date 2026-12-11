using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Custody;

/// <summary>
/// The writers that meet at the chain open no more connections than they may have in flight. Under load, opening one more can outlast the 15 seconds Npgsql allows,
/// and no seed replays a timing, so the case is fixed as the plan with the most appends and checked by the number of connections, which does not depend on the load.
/// </summary>
[Trait("Category", "Database")]
public sealed class CustodyChainConnectionTests : IClassFixture<CustodyDatabase>
{
    private const int Writers = 5;

    private readonly CustodyDatabase database;

    public CustodyChainConnectionTests(CustodyDatabase database)
    {
        this.database = database;
    }

    [DatabaseFact]
    public async Task WritersThatMeetAtTheChainOpenNoMoreConnectionsThanTheyMayHaveInFlight()
    {
        var people = new PlannedPeople(await database.PersonAsync(active: true), await database.PersonAsync(active: false));
        var writers = await ConcurrentWriters.PooledAsync(database, people);
        var plan = new WriterPlan([.. Enumerable.Repeat(Appends(), Writers)]);

        var run = await Task.Run(() => writers.Run(plan), TestContext.Current.CancellationToken);

        Assert.Equal(Writers * WriterPlan.MostAppendsPerWriter, run.Answers.Count);
        Assert.InRange(database.PhysicalConnections, 1, ConcurrentWriters.MostInFlight);
    }

    private static IReadOnlyList<PlannedAppend> Appends() =>
        [.. Enumerable.Repeat(new PlannedAppend(PlannedAuthor.System, Corrects: false), WriterPlan.MostAppendsPerWriter)];
}
