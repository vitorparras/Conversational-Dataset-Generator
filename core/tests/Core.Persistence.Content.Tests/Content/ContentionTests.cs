using Core.Persistence.Tests.Fixtures;
using Xunit.Sdk;

namespace Core.Persistence.Tests.Content;

/// <summary>The wait for a writing held by another ends with the writing, and says why it did not wait.</summary>
[Trait("Category", "Database")]
public sealed class ContentionTests
{
    private const string Hold = "SELECT 1";

    [DatabaseFact]
    public async Task WritingThatEndsWithoutWaitingEndsTheWait()
    {
        await using var world = await ContentWorld.CreateAsync();

        var failure = await Assert.ThrowsAsync<FailException>(() => Contention.WhileHeldAsync(world, () => Task.FromResult(1), Hold, Hold));

        Assert.Equal("The writing ended without waiting for the first: RanToCompletion", failure.Message);
    }

    [DatabaseFact]
    public async Task FailureOfTheWritingIsTheReasonGiven()
    {
        await using var world = await ContentWorld.CreateAsync();

        var failure = await Assert.ThrowsAsync<FailException>(
            () => Contention.WhileHeldAsync(world, () => Task.FromException<int>(new InvalidOperationException("zqx-recusa")), Hold, Hold));

        Assert.Contains("zqx-recusa", failure.Message, StringComparison.Ordinal);
    }
}
