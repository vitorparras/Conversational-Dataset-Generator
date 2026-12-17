using Core.Persistence.Content.Rerun;

namespace Core.Persistence.Tests.Content;

/// <summary>A batch read again is laid out as before only when both its form and its items are the same.</summary>
public sealed class RerunBatchTests
{
    private static readonly RerunBatch Held = new(Conversation: true, [new RerunBatchItem(7, Emptied: false, 9)]);

    [Fact]
    public void BatchWithTheSameFormAndTheSameItemsIsTheSame() => Assert.True(Held.Same(new(Conversation: true, [new RerunBatchItem(7, Emptied: false, 9)])));

    [Fact]
    public void BatchWithTheSameItemsInAnotherFormIsAnother() => Assert.False(Held.Same(Held with { Conversation = false }));

    [Fact]
    public void BatchWithOtherItemsInTheSameFormIsAnother() => Assert.False(Held.Same(Held with { Items = [new RerunBatchItem(7, Emptied: true, null)] }));
}
