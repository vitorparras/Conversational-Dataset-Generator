using Core.Persistence.Custody;
using Core.Persistence.Tests.Fixtures;
using static Core.Host.Tests.ReleaseCheckServiceTests;

namespace Core.Host.Tests.Releasing;

/// <summary>The worker that checks the requests also makes the productions, one set at a time, and what holds the productions of a domain does not hold its checks. The host as it is installed runs it.</summary>
[Trait("Category", "Database")]
public sealed class ReleaseProductionWorkerTests
{
    private const string Results = "SELECT string_agg(COALESCE(check_outcome, 'none'), ',' ORDER BY id) FROM content.export_request";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task ChecksAndProductionsAreMadeOneSetAtATime()
    {
        await using var world = await ProductionWorld.SentAsync();
        _ = await ExportDecisionRoutes.AskedAsync(world.Release, check: null);
        var (reading, most) = (0, 0);
        world.Release.Key.BeforeNextReading = ReadAsync;

        _ = await RunUntilIdleAsync(world.Release.Inner.Submissions.DataSource, world.Release.Selections, world.Production());

        Assert.Equal(("clear,clear", "ready:made", 1), (await world.Release.Inner.ScalarAsync(Results), await world.StatesAsync(), most));

        async Task ReadAsync()
        {
            world.Release.Key.BeforeNextReading = ReadAsync;
            most = Math.Max(most, Interlocked.Increment(ref reading));
            await Task.Delay(TimeSpan.FromMilliseconds(50), Token);
            _ = Interlocked.Decrement(ref reading);
        }
    }

    [DatabaseFact]
    public async Task ProductionThatKeepsFailingDoesNotHoldTheChecksOfItsDomain()
    {
        await using var world = await ProductionWorld.SentAsync();
        _ = await ExportDecisionRoutes.AskedAsync(world.Release, check: null);
        await world.Release.Inner.Submissions.Database.ExecuteAsSuperuserAsync(
            "CREATE FUNCTION public.zqx_refuse() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'zqx'; END $$; "
            + "CREATE TRIGGER a_zqx_refuse BEFORE UPDATE ON content.export_run FOR EACH ROW EXECUTE FUNCTION public.zqx_refuse()");

        var lines = await RunUntilIdleAsync(world.Release.Inner.Submissions.DataSource, world.Release.Selections, world.Production());

        Assert.Equal(("clear,clear", "queued"), (await world.Release.Inner.ScalarAsync(Results), await world.StatesAsync()));
        Assert.Contains(lines, line => line.StartsWith("Error: Produção da exportação interrompida no domínio 1: PostgresException P0001;", StringComparison.Ordinal));
        Assert.All(lines, line => Assert.DoesNotContain("zqx", line, StringComparison.Ordinal));
    }

    [DatabaseFact]
    public async Task HostAsItIsInstalledMakesTheProductionThatWaited()
    {
        await using var world = await ProductionWorld.SentAsync();
        await world.SealAsync(CustodyAuthor.Person(world.Release.Inner.Curator));

        await RunInstalledWhileAsync(world.Release, "SELECT state FROM content.export_run", "queued");

        Assert.Equal("ready:made", await world.StatesAsync());
    }
}
