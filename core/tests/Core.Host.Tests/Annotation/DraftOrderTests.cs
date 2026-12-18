using System.Globalization;
using Core.Host.Marking;
using Core.Host.Screens;

namespace Core.Host.Tests.Annotation;

/// <summary>
/// The order of the sendings of a draft: what the last one marked stands whatever arrives late from its page, a late one adds only the items nothing after it showed in its page, and two
/// pages of the item have their marks joined until a recording ends the draft.
/// </summary>
public sealed class DraftOrderTests
{
    private const string Page = "zqx-pagina";

    private const string Other = "zqx-outra";

    private static readonly MarkingForm.Marked Older = MarkingForm.Marked.Nothing with { Principal = "zqx-cat-a" };

    private static readonly MarkingForm.Marked Newer = MarkingForm.Marked.Nothing with { Principal = "zqx-cat-b" };

    private static readonly DraftOrder.Recordings Nothing = new(null, null);

    private readonly DraftOrder order = new();

    private readonly LevelMarks read = new();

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
        var reloaded = new LevelMarks();
        _ = order.Take(new(Page, 2), read, Older, [7]);
        _ = order.Take(new(Other, 1), reloaded, Newer, [8]);

        var taken = order.Take(new(Page, 1), read, Older, [8, 9]);

        Assert.Same(reloaded, taken.Read);
        Assert.Equal((Newer, true, false), (taken.Given, taken.Late, taken.Recorded));
        Assert.Equal([8, 9], taken.Seen);
    }

    [Fact]
    public void SendingOfAPageOpenedBeforeTheMarksOfAnotherIsJoinedToThem()
    {
        var reloaded = new LevelMarks { Showed = MarkingForm.Marked.Nothing };
        read.Showed = Older;
        _ = order.Take(new(Page, 1), reloaded, Newer, [7]);

        var taken = order.Take(new(Other, 1), read, Older with { Reason = "zqx-motivo" }, [7]);

        Assert.Equal((Newer.Principal, "zqx-motivo"), (taken.Given.Principal, taken.Given.Reason));
        Assert.Same(Older, taken.Before);
        Assert.Equal(taken.Given, order.Last?.Given);
    }

    [Fact]
    public void FirstSendingOfADraftStandsAsItCame()
    {
        read.Showed = Older;

        var taken = order.Take(new(Page, 1), read, Newer, [7]);

        Assert.Same(Newer, taken.Given);
        Assert.Null(taken.Before);
    }

    // The server started again: the marks another page left in the database stay.
    [Fact]
    public void SendingIsJoinedToTheDraftOfTheDatabaseWhenNoneIsRemembered()
    {
        read.Showed = MarkingForm.Marked.Nothing;
        order.Follow(Nothing, drafted: true);
        order.Resume(read, Older);

        var taken = order.Take(new(Page, 1), read, MarkingForm.Marked.Nothing with { Reason = "zqx-motivo" }, [7]);
        order.Resume(read, Newer);

        Assert.Equal((Older.Principal, "zqx-motivo"), (taken.Given.Principal, taken.Given.Reason));
        Assert.Same(taken.Given, order.Last?.Given);
    }

    [Fact]
    public void WhatThePageShowedOfADraftThatEndedIsAllItsOwnInTheNextOne()
    {
        var (before, reloaded) = (new LevelMarks { Order = order, Showed = Older }, new LevelMarks { Order = order });
        _ = order.Take(new(Page, 1), before, Older, [7]);
        order.Follow(new(5, 5), drafted: false);
        _ = order.Take(new(Other, 1), reloaded, MarkingForm.Marked.Nothing with { Reason = "zqx-motivo" }, [7]);

        var taken = order.Take(new(Page, 2), before, Older, [7]);

        Assert.Equal((Older.Principal, "zqx-motivo"), (taken.Given.Principal, taken.Given.Reason));
        Assert.Equal(1, order.Ends);
    }

    // The page sends again, with the number it had, what the connection dropped.
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void SendingOfAPageFromBeforeTheRecordingIsOfNoDraft(long number)
    {
        order.Follow(Nothing, drafted: false);
        _ = order.Take(new(Page, 2), read, Older, [7]);
        order.Follow(new(5, 5), drafted: true);
        _ = order.Take(new(Other, 1), read, Newer, [7]);

        var taken = order.Take(new(Page, number), read, Older, [9]);

        Assert.Equal((true, true), (taken.Late, taken.Recorded));
        Assert.Empty(taken.Seen);
    }

    // Another tab that stays open after the recording marks something new.
    [Fact]
    public void PageThatMarksAfterTheRecordingStartsAnotherDraft()
    {
        order.Follow(Nothing, drafted: false);
        _ = order.Take(new(Page, 2), read, Older, [7]);
        _ = order.Take(new(Other, 1), read, Older, [9]);
        order.Follow(new(5, 5), drafted: false);

        var next = order.Take(new(Page, 4), read, Newer, [7]);
        var late = order.Take(new(Page, 3), read, Older, [7, 9]);
        var before = order.Take(new(Page, 1), read, Older, [7, 11]);

        Assert.Equal((Newer, false, false), (next.Given, next.Late, next.Recorded));
        Assert.Equal((Newer, true, false), (late.Given, late.Late, late.Recorded));
        Assert.Equal([9], late.Seen);
        Assert.True(before.Recorded);
        Assert.Empty(before.Seen);
    }

    // The annotation of the whole material, recorded in another tab, takes the draft of the whole and leaves the one of the item.
    [Theory]
    [InlineData(false, null, 9L, true)]
    [InlineData(true, null, 9L, false)]
    [InlineData(false, 9L, 9L, false)]
    [InlineData(true, 9L, 9L, false)]
    [InlineData(true, null, null, true)]
    public void DraftEndsWithARecordingOfItsLevel(bool whole, long? ofItem, long? ofMaterial, bool stands)
    {
        order.Follow(Nothing, drafted: false);
        _ = order.Take(new(Page, 2), read, Older with { Whole = whole }, [7]);

        order.Follow(new(ofItem, ofMaterial), drafted: true);
        var late = order.Take(new(Page, 1), read, Older, [9]);

        Assert.Equal((stands, !stands), (order.Last is not null, late.Recorded));
        Assert.Equal(stands ? [9] : [], late.Seen);
    }

    // The draft past its term, or of an assignment that ended, is not brought back by what the server remembers of it; one that was not kept is.
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void DraftTheDatabaseKeepsNoMoreEndsUnlessItWasNotKept(bool unkept, bool stands)
    {
        order.Follow(Nothing, drafted: false);
        _ = order.Take(new(Page, 1), read, Older, [7]);
        read.Unkept = unkept;

        order.Follow(Nothing, drafted: false);

        Assert.Equal(stands, order.Last is not null);
    }

    [Fact]
    public void DraftSentWhenTheRecordingsCouldNotBeReadEndsWithTheNextOne()
    {
        _ = order.Take(new(Page, 1), read, Older, [7]);

        order.Follow(new(5, 5), drafted: true);
        var first = order.Last;
        order.Follow(new(6, 6), drafted: true);

        Assert.NotNull(first);
        Assert.Null(order.Last);
    }

    // The person recorded at the level, and the draft is over before the database is read again: what each page sent until then is of none.
    [Fact]
    public void DraftEndedAtOnceTakesWhatEachPageSentUntilThen()
    {
        order.End();
        _ = order.Take(new(Page, 1), read, Older, [7]);

        order.End();

        Assert.Equal(((DraftOrder.Standing?)null, 1), (order.Last, order.Ends));
        Assert.True(order.Take(new(Page, 1), read, Newer, [7]).Recorded);
        Assert.Equal((false, Newer), (order.Take(new(Page, 2), read, Newer, [7]).Recorded, order.Last?.Given));
    }

    // The page was loaded without the last sending of the one before, and recorded: that sending comes only then.
    [Fact]
    public void SendingAwaitedBeforeTheRecordingIsOfNoDraftAfterIt()
    {
        order.Follow(Nothing, drafted: false);
        order.Await(new(Page, 2), Nothing);
        order.Follow(new(5, 5), drafted: false);
        order.Await(new(Page, 2), new(5, 5));

        Assert.True(order.Take(new(Page, 1), read, Older, [7]).Recorded);
        Assert.True(order.Take(new(Page, 2), read, Older, [7]).Recorded);
        Assert.False(order.Take(new(Page, 3), read, Newer, [7]).Recorded);
    }

    [Fact]
    public void SendingAwaitedWithNothingRecordedSinceIsOfTheDraft()
    {
        order.Follow(Nothing, drafted: false);
        order.Await(new(Page, 2), Nothing);
        _ = order.Take(new(Other, 1), new(), Newer, [7]);
        order.Follow(new(null, 9), drafted: true);

        Assert.False(order.Take(new(Page, 1), read, Older, [7]).Recorded);
        Assert.Equal([7], order.Take(new(Page, 2), read, Older, [7]).Seen);
    }

    [Fact]
    public void SendingAwaitedLongestAgoIsForgottenBeyondTheLimit()
    {
        order.Follow(Nothing, drafted: false);
        order.Await(new(Page, 2), Nothing);
        order.Await(new(Other, 2), Nothing);
        foreach (var page in Enumerable.Range(0, RecentPages<string, long>.Limit - 1))
        {
            order.Await(new(string.Create(CultureInfo.InvariantCulture, $"zqx-mais-{page}"), 1), Nothing);
        }

        order.Follow(new(5, 5), drafted: false);

        Assert.True(order.Take(new(Other, 1), read, Older, [7]).Recorded);
        Assert.False(order.Take(new(Page, 1), read, Older, [7]).Recorded);
    }

    // Only the pages that sent most lately are remembered, so a person who loads the item again and again keeps no more of them.
    [Fact]
    public void PageThatSentLongestAgoIsForgottenBeyondTheLimit()
    {
        _ = order.Take(new(Page, 2), read, Newer, [7]);
        _ = order.Take(new(Other, 2), read, Newer, [8]);
        foreach (var page in Enumerable.Range(0, RecentPages<string, long>.Limit - 1))
        {
            _ = order.Take(new(string.Create(CultureInfo.InvariantCulture, $"zqx-mais-{page}"), 1), read, Newer, [9]);
        }

        Assert.True(order.Take(new(Other, 1), read, Older, [8]).Late);
        Assert.False(order.Take(new(Page, 1), read, Older, [7]).Late);
    }

    // What each item was shown by is remembered only for the items shown most lately, so a page that sends ever more items keeps no more of them.
    [Theory]
    [InlineData(DraftOrder.ShownLimit - 1, false)]
    [InlineData(DraftOrder.ShownLimit, true)]
    public void ItemShownLongestAgoIsForgottenBeyondTheLimit(int others, bool forgotten)
    {
        _ = order.Take(new(Page, 2), read, Newer, [7]);
        _ = order.Take(new(Other, 1), read, Newer, [.. Enumerable.Range(1000, others).Select(item => (long)item)]);

        var taken = order.Take(new(Page, 1), read, Older, [7]);

        Assert.Equal((Newer, true), (taken.Given, taken.Late));
        Assert.Equal(forgotten ? [7] : [], taken.Seen);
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
