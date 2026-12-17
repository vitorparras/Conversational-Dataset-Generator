using Core.Host.Marking;
using Core.Host.Screens;

namespace Core.Host.Tests.Annotation;

/// <summary>The order of the sendings of a draft: what the last one marked stands whatever arrives after it, and a late one adds only the items no later one showed.</summary>
public sealed class DraftOrderTests
{
    private static readonly MarkingForm.Marked Older = MarkingForm.Marked.Nothing with { Principal = "zqx-cat-a" };

    private static readonly MarkingForm.Marked Newer = MarkingForm.Marked.Nothing with { Principal = "zqx-cat-b" };

    private readonly DraftOrder order = new();

    [Theory]
    [InlineData(1L, 2L)]
    [InlineData(2L, 2L)]
    [InlineData(null, 2L)]
    [InlineData(2L, null)]
    public void SendingThatIsNotOlderTakesThePlaceOfTheOneBefore(long? before, long? after)
    {
        _ = order.Take(before, Older, [7]);

        var taken = order.Take(after, Newer, [7]);

        Assert.Equal((Newer, false), (taken.Given, taken.Late));
        Assert.Equal([7], taken.Seen);
    }

    [Fact]
    public void LateSendingOfTheSameItemsBringsNothing()
    {
        _ = order.Take(2, Newer, [7, 8]);

        var taken = order.Take(1, Older, [7]);

        Assert.Equal((Newer, true), (taken.Given, taken.Late));
        Assert.Empty(taken.Seen);
    }

    [Fact]
    public void LateSendingDoesNotMakeRoomForAnotherLateOne()
    {
        _ = order.Take(3, Newer, [7]);
        _ = order.Take(1, Older, [7]);

        var taken = order.Take(2, Older, [7]);

        Assert.Equal((Newer, true), (taken.Given, taken.Late));
        Assert.Empty(taken.Seen);
    }

    [Fact]
    public void LateSendingBringsOnlyTheItemsNoLaterOneShowed()
    {
        _ = order.Take(3, Newer, [7]);

        var taken = order.Take(2, Older, [7, 9]);
        var later = order.Take(1, Older, [9, 11]);

        Assert.Equal((Newer, true), (taken.Given, taken.Late));
        Assert.Equal([9], taken.Seen);
        Assert.Equal([11], later.Seen);
    }

    [Fact]
    public void SendingWithNoNumberStartsTheOrderAgain()
    {
        _ = order.Take(9, Older, [7]);
        _ = order.Take(null, Older, [7]);

        var taken = order.Take(1, Newer, [7]);

        Assert.Equal((Newer, false), (taken.Given, taken.Late));
        Assert.Equal([7], taken.Seen);
    }
}
