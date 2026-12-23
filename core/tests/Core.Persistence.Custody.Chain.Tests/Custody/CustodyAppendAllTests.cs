using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Custody.Chain.Append;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Custody;

/// <summary>Events added together: all of them or none, the first refusal is the answer, and there is no answer when there was none to add.</summary>
[Trait("Category", "Database")]
public sealed class CustodyAppendAllTests : IClassFixture<CustodyDatabase>
{
    private readonly CustodyDatabase database;

    public CustodyAppendAllTests(CustodyDatabase database)
    {
        this.database = database;
    }

    [DatabaseFact]
    public async Task EveryEventIsKeptInTheOrderGiven()
    {
        var result = await AllAsync(Of(CustodyAuthor.System, 14001), Of(CustodyAuthor.System, 14002));

        Assert.Equal(CustodyOutcome.Appended, result?.Outcome);
        Assert.Equal([14001L, 14002L], await KeptAsync(14001, 14002));
    }

    [DatabaseFact]
    public async Task FirstRefusalIsTheAnswerAndNoEventIsKept()
    {
        var deactivated = CustodyAuthor.Person(await database.PersonAsync(active: false));

        var result = await AllAsync(Of(CustodyAuthor.System, 14101), Of(deactivated, 14102), Of(CustodyAuthor.System, 14103));

        Assert.Equal(CustodyOutcome.ActorDeactivated, result?.Outcome);
        Assert.Empty(await KeptAsync(14101, 14102, 14103));
    }

    [DatabaseFact]
    public async Task WithNoEventToAddThereIsNoAnswer()
    {
        Assert.Null(await AllAsync());
    }

    private static CustodyEvent Of(CustodyAuthor author, long item) =>
        CustodyEvent.Of(author, new CustodyItem(CustodyItemKind.Person, item), CustodyStep.PersonCreated, CustodyReason.AdministrativeAct);

    private async Task<CustodyResult?> AllAsync(params CustodyEvent[] pending)
    {
        var token = TestContext.Current.CancellationToken;
        return await CustodyTransaction.RunAsync(await database.DataSourceAsync(), scope => CustodyAppend.AllAsync(scope, pending, token), token);
    }

    private async Task<IEnumerable<long>> KeptAsync(params long[] items) =>
        (await database.EventsAsync()).OrderBy(row => row.Sequence).Select(row => row.ItemId).Where(items.Contains);
}
