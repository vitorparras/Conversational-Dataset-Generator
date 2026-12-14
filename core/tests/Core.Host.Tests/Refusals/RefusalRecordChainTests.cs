using System.Globalization;
using Core.Host.Endpoints;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Tests.Fixtures;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace Core.Host.Tests.Refusals;

/// <summary>A refusal the chain answers without taking it, as it answers for a person deactivated, writes nothing and leaves its minute open for the next of the same person, route and reason.</summary>
[Trait("Category", "Database")]
public sealed class RefusalRecordChainTests
{
    private const string Route = "/esvaziamento";

    [DatabaseFact]
    public async Task ARefusalTheChainAnswersWithoutTakingLeavesItsMinuteOpen()
    {
        await using var database = await ScratchDatabase.MigratedAsync();
        await database.RunAsOwnerAsync("INSERT INTO public.person (name, function_name, active) VALUES ('zqx-desativada', 'Curadoria do acervo', false)");
        var person = long.Parse((await database.FirstColumnAsOwnerAsync("SELECT id::text FROM public.person WHERE name = 'zqx-desativada'"))[0], CultureInfo.InvariantCulture);
        await using var source = NpgsqlDataSource.Create(database.AppConnectionString);
        var clock = new ManualClock();
        var minute = new RefusalMinute();

        await new RefusalRecord(new CustodyChain(source), minute, clock).RecordAsync(person, AccessRefusal.NotReached, Route, NullLogger.Instance);

        Assert.True(await minute.AdmitsAsync(person, Route, AccessRefusal.NotReached, clock.GetUtcNow()));
        Assert.Equal(["0"], await database.FirstColumnAsOwnerAsync("SELECT count(*)::text FROM public.custody_event WHERE step = 'access_refused'"));
    }
}
