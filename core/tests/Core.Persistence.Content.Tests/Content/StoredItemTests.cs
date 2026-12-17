using Core.Persistence.Content;
using Core.Persistence.Content.Rerun;

namespace Core.Persistence.Tests.Content;

/// <summary>An item read again is the one its answer was prepared from only when the key of its text is the same in both halves: the epoch and the wrapped bytes.</summary>
public sealed class StoredItemTests
{
    private static readonly RerunItemSource.StoredItem Held = Under(1, 1, 2, 3);

    [Fact]
    public void ItemWithTheSameBytesUnderTheSameKeyIsTheSame() => Assert.True(Held.Same(Under(1, 1, 2, 3)));

    [Fact]
    public void ItemWhoseKeyDiffersOnlyInTheEpochIsAnother() => Assert.False(Held.Same(Under(2, 1, 2, 3)));

    [Fact]
    public void ItemWhoseKeyDiffersOnlyInTheWrappedBytesIsAnother() => Assert.False(Held.Same(Under(1, 1, 2, 4)));

    private static RerunItemSource.StoredItem Under(int epoch, params byte[] wrapped) => new([7], [8], [9], "zqx", new ContentKey(epoch, wrapped));
}
