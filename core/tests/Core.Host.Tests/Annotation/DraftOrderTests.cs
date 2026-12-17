using Core.Host.Marking;
using Core.Host.Screens;

namespace Core.Host.Tests.Annotation;

/// <summary>The order of the sendings of a draft: what the last one marked stands whatever arrives late from its page, and a late one adds only the items nothing after it showed.</summary>
public sealed class DraftOrderTests
{
    private const string Page = "zqx-pagina";

    private const string Other = "zqx-outra";

    private static readonly MarkingForm.Marked Older = MarkingForm.Marked.Nothing with { Principal = "zqx-cat-a" };

    private static readonly MarkingForm.Marked Newer = MarkingForm.Marked.Nothing with { Principal = "zqx-cat-b" };

    private readonly DraftOrder order = new();

    private readonly ReadItems read = new();

    [Theory]
    [InlineData("zqx-pagina:1", "zqx-pagina:2")]
    [InlineData("zqx-pagina:2", "zqx-pagina:2")]
    [InlineData("zqx-pagina:9", "zqx-outra:1")]
    [InlineData(null, "zqx-pagina:1")]
    [InlineData("zqx-pagina:9", null)]
    public void SendingThatIsNotLateTakesThePlaceOfTheOneBefore(string? before, string? after)
    {
        _ = order.Take(DraftOrder.PlaceOf(before), read, Older, [7]);

        var taken = order.Take(DraftOrder.PlaceOf(after), read, Newer, [7]);

        Assert.Equal((Newer, false), (taken.Given, taken.Late));
        Assert.Equal([7], taken.Seen);
    }

    [Fact]
    public void LateSendingOfTheSameItemsBringsNothing()
    {
        _ = order.Take(new(Page, 2), read, Newer, [7, 8]);

        var taken = order.Take(new(Page, 1), read, Older, [7]);

        Assert.Equal((Newer, true), (taken.Given, taken.Late));
        Assert.Empty(taken.Seen);
    }

    [Fact]
    public void LateSendingDoesNotMakeRoomForAnotherLateOne()
    {
        _ = order.Take(new(Page, 3), read, Newer, [7]);
        _ = order.Take(new(Page, 1), read, Older, [7]);

        var taken = order.Take(new(Page, 2), read, Older, [7]);

        Assert.Equal((Newer, true), (taken.Given, taken.Late));
        Assert.Empty(taken.Seen);
    }

    [Fact]
    public void LateSendingBringsOnlyTheItemsNoLaterOneShowed()
    {
        _ = order.Take(new(Page, 4), read, Newer, [7]);

        var first = order.Take(new(Page, 2), read, Older, [7, 9]);
        var between = order.Take(new(Page, 3), read, Older, [9]);
        var before = order.Take(new(Page, 1), read, Older, [9, 11]);

        Assert.Equal((Newer, true), (first.Given, first.Late));
        Assert.Equal([9], first.Seen);
        Assert.Equal([9], between.Seen);
        Assert.Equal([11], before.Seen);
    }

    // The person went back to the first page, whose numbers are lower than those of the second.
    [Fact]
    public void PageThePersonGoesBackToStillCounts()
    {
        _ = order.Take(new(Page, 1), read, Older, [7]);
        _ = order.Take(new(Other, 5), read, Older, [7]);

        var taken = order.Take(new(Page, 2), read, Newer, [7]);

        Assert.Equal((Newer, false), (taken.Given, taken.Late));
        Assert.Equal([7], taken.Seen);
    }

    [Theory]
    [InlineData("zqx-outra:1")]
    [InlineData(null)]
    public void LateSendingOfThePageBeforeLeavesWhatCameAfterIt(string? after)
    {
        _ = order.Take(new(Page, 3), read, Older, [7]);
        _ = order.Take(DraftOrder.PlaceOf(after), read, Newer, [9]);

        var taken = order.Take(new(Page, 2), read, Older, [9, 11]);

        Assert.Equal((Newer, true), (taken.Given, taken.Late));
        Assert.Equal([11], taken.Seen);
    }

    // The page was loaded again, and what it marked since stands under its own opening.
    [Fact]
    public void LateSendingIsAddedToTheOpeningWhoseMarksStand()
    {
        var reloaded = new ReadItems();
        _ = order.Take(new(Page, 2), read, Older, [7]);
        _ = order.Take(new(Other, 1), reloaded, Newer, [8]);

        var taken = order.Take(new(Page, 1), read, Older, [8, 9]);

        Assert.Same(reloaded, taken.Read);
        Assert.Equal((Newer, true, false), (taken.Given, taken.Late, taken.Recorded));
        Assert.Equal([9], taken.Seen);
    }

    // The page sends again, with the number it had, what the connection dropped.
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void SendingOfAPageFromBeforeTheRecordingIsOfNoDraft(long number)
    {
        _ = order.Take(new(Page, 2), read, Older, [7]);
        order.Close();
        _ = order.Take(new(Other, 1), read, Newer, [7]);

        var taken = order.Take(new(Page, number), read, Older, [9]);

        Assert.Equal((true, true), (taken.Late, taken.Recorded));
        Assert.Empty(taken.Seen);
    }

    // Another tab that stays open after the recording marks something new.
    [Fact]
    public void PageThatMarksAfterTheRecordingStartsAnotherDraft()
    {
        _ = order.Take(new(Page, 2), read, Older, [7]);
        _ = order.Take(new(Other, 1), read, Older, [9]);
        order.Close();

        var next = order.Take(new(Page, 4), read, Newer, [7]);
        var late = order.Take(new(Page, 3), read, Older, [7, 9]);
        var before = order.Take(new(Page, 1), read, Older, [7, 11]);

        Assert.Equal((Newer, false, false), (next.Given, next.Late, next.Recorded));
        Assert.Equal((Newer, true, false), (late.Given, late.Late, late.Recorded));
        Assert.Equal([9], late.Seen);
        Assert.True(before.Recorded);
        Assert.Empty(before.Seen);
    }

    [Fact]
    public void PlaceIsThePageAndTheNumber() => Assert.Equal(new DraftOrder.Place(Page, 12), DraftOrder.PlaceOf("zqx-pagina:12"));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("12")]
    [InlineData(":12")]
    [InlineData("zqx-pagina:")]
    [InlineData("zqx-pagina:-1")]
    [InlineData("zqx-pagina:1:2")]
    [InlineData("zqx-pagina-zqx-pagina-zqx-pagina-zqx-pagina-zqx-pagina-zqx-pagina:1")]
    public void PlaceThatIsNotUnderstoodIsNone(string? sent) => Assert.Null(DraftOrder.PlaceOf(sent));
}
