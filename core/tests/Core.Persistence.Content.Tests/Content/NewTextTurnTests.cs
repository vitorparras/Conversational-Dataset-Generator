using Core.Persistence.Content;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Content;

/// <summary>The turn to record a new text is of one person in one domain: the second of the same person waits for the first, and who writes elsewhere does not.</summary>
[Trait("Category", "Database")]
public sealed class NewTextTurnTests
{
    private const long Person = 3;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task SecondTurnOfTheSamePersonWaitsForTheFirst()
    {
        await using var world = await ContentWorld.CreateAsync();
        await using var first = await ContentTransaction.BeginAsync(world.DataSource, world.Actor, 1, Token);
        await using var second = await ContentTransaction.BeginAsync(world.DataSource, world.Actor, 1, Token);
        await using var elsewhere = await ContentTransaction.BeginAsync(world.DataSource, ContentActor.Of(SystemWork.GuaranteeCheck), 2, Token);
        await NewTextTurn.TakeAsync(first.AsCustodyScope(), 1, Person, Token);

        await NewTextTurn.TakeAsync(elsewhere.AsCustodyScope(), 2, Person, Token).WaitAsync(TimeSpan.FromSeconds(30), Token);
        await NewTextTurn.TakeAsync(elsewhere.AsCustodyScope(), 1, Person + 1, Token).WaitAsync(TimeSpan.FromSeconds(30), Token);
        var waiting = NewTextTurn.TakeAsync(second.AsCustodyScope(), 1, Person, Token);
        await Contention.UntilSomeoneWaitsAsync(world, writing: waiting);
        await first.CommitAsync(Token);

        await waiting.WaitAsync(TimeSpan.FromSeconds(30), Token);
    }
}
