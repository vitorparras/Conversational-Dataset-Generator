namespace Core.Agreement.Tests;

/// <summary>What may be told of the counts of an opinion: nothing small, nothing that changed little since another opinion, and nothing a known sum gives back.</summary>
public sealed class ReadinessDisclosureTests
{
    private const int Limit = 5;
    private static readonly ReadinessCounts Whole = new() { Settled = 900, Resolved = 70, PendingToldAlike = true, ItemsToldAlike = true };

    [Fact]
    public void CountsOfTheLimitAreToldWithTheirTotal()
    {
        var shown = Shown(Whole with { Excluded = Out(("emptied", 12), ("neither", Limit), ("reason:x", 28)) });

        Assert.Equal((0, 0, 70, 970, 33), (shown.Missing, shown.Open, shown.Resolved, shown.Items, shown.ExcludedInAll));
        Assert.Equal([("neither", Limit), ("reason:x", 28)], Rows(shown));
    }

    // The items the progress and the agreement told less the emptied, few or many, would give a few items back.
    [Theory]
    [InlineData(3)]
    [InlineData(12)]
    public void EmptiedAreNeverToldNorHideAnother(int emptied)
    {
        var shown = Shown(Whole with { Excluded = Out(("emptied", emptied), ("neither", 28)) });

        Assert.Equal([("neither", 28)], Rows(shown));
        Assert.Equal((70, 970, 28), (shown.Resolved, shown.Items, shown.ExcludedInAll));
    }

    [Fact]
    public void SmallReasonTakesTheNextSmallestAlongAndTheTotals()
    {
        var shown = Shown(Whole with { Excluded = Out(("emptied", 12), ("neither", 2), ("reason:x", 28)) });

        Assert.Equal([("neither", null), ("reason:x", null)], Rows(shown));
        Assert.Equal((70, null, null), (shown.Resolved, shown.Items, shown.ExcludedInAll));
    }

    [Fact]
    public void SmallReasonTakesTheResolvedAlongWhenTheyAreAllThatDiverged()
    {
        // The agreement screen tells the share of 40 that diverged: with 37 resolved told, the 3 would come back.
        var shown = Shown(Whole with { Resolved = 37, Excluded = Out(("neither", 3)) });

        Assert.Null(shown.Resolved);
        Assert.Equal([("neither", null)], Rows(shown));
    }

    [Fact]
    public void FewDecidedHideThePending()
    {
        // The progress tells 33 items and hides the 3 decided: 33 less 20 and 10 would give them back.
        var shown = Shown(Whole with { Settled = 3, Resolved = 0, Unread = 8, Partial = 12, Open = 10 });

        Assert.Equal((null, null), Pending(shown));
        Assert.Equal(33, shown.Items);
    }

    [Fact]
    public void FewPendingTakeAReasonAlong()
    {
        // The progress tells 100 items and hides the rest: with the 97 told, the 3 open would come back.
        var shown = Shown(Whole with { Settled = 0, Resolved = 0, Open = 3, Excluded = Out(("neither", 97)) });

        Assert.Equal((null, null), Pending(shown));
        Assert.Equal([("neither", null)], Rows(shown));
    }

    [Fact]
    public void FewSettledTakeAnotherOfTheDecidedAlong()
    {
        // The progress tells 43 decided: with 28 and 12 told, the 3 settled would come back.
        var shown = Shown(Whole with { Settled = 3, Resolved = 12, Excluded = Out(("emptied", 7), ("reason:x", 28)) });

        Assert.Null(shown.Resolved);
        Assert.Equal([("reason:x", 28)], Rows(shown));
        Assert.Equal(15, shown.Items);
    }

    [Fact]
    public void FewSettledTakeTheFirstOfTwoEqualReasonsAndNotTheNoneResolved()
    {
        // Hiding a none covers nothing, and between two reasons of the same size the code decides.
        var shown = Shown(Whole with { Settled = 3, Resolved = 0, Unread = 20, Excluded = Out(("reason:y", 28), ("reason:x", 28)) });

        Assert.Equal((0, null), (shown.Resolved, shown.Items));
        Assert.Equal([("reason:x", null), ("reason:y", 28)], Rows(shown));
    }

    [Fact]
    public void ReasonHiddenByTheDecidedIsClosedAmongTheOnesLeftOutToo()
    {
        // Nothing resolved: the 2 settled take the 6 of the reason, which stay alone among the ones left out and are enough by themselves.
        var shown = Shown(Whole with { Settled = 2, Resolved = 0, Excluded = Out(("emptied", 9), ("reason:x", 6)) });

        Assert.Equal([("reason:x", null)], Rows(shown));
        Assert.Equal((0, null), (shown.Resolved, shown.Items));
    }

    [Theory]
    [InlineData(17, 0, 9, true, 70)]
    [InlineData(0, 17, 9, true, 70)]
    [InlineData(8, 9, 0, true, 70)]
    [InlineData(17, 0, 2, false, null)]
    [InlineData(2, 15, 9, false, 70)]
    [InlineData(15, 2, 9, false, 70)]
    [InlineData(4, 0, 0, false, 70)]
    public void PendingAreToldTogetherOrNotAtAll(int unread, int partial, int open, bool told, int? resolved)
    {
        var counts = Whole with { Unread = unread, Partial = partial, Open = open };

        var shown = Shown(counts);

        Assert.Equal(told ? (unread + partial, open) : (null, null), (shown.Missing, shown.Open));
        Assert.Equal((null, null), Pending(Shown(counts with { PendingToldAlike = false })));
        // The resolved and the open are the ones that diverged, a sum known: with few open, the resolved would give them back.
        Assert.Equal((resolved, 970 + unread + partial + open), (shown.Resolved, shown.Items));
    }

    [Fact]
    public void ItemsAreToldOnlyAsTheProgressTellsThem()
    {
        // The progress told 3 items more with their text, and 3 fewer were emptied.
        var shown = Shown(Whole with { ItemsToldAlike = false, Excluded = Out(("emptied", 23), ("neither", 28)) });

        Assert.Null(shown.Items);
        Assert.Equal([("neither", 28)], Rows(shown));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void SomethingStaysHiddenWhenTheProgressIsOfAnotherMoment(bool pending, bool items)
    {
        // With every count told, their sum less the one the progress told before would be what changed since.
        var counts = Whole with { Settled = 0, Resolved = 70, Excluded = Out(("neither", 28)) };

        Assert.Equal([("neither", 28)], Rows(Shown(counts)));
        Assert.Equal([("neither", null)], Rows(Shown(counts with { PendingToldAlike = pending, ItemsToldAlike = items })));
    }

    [Fact]
    public void PendingHiddenAreNotWhatStaysHiddenOfTheDecided()
    {
        // The progress told another count of decided: with the 70 and the 28 told, what changed since comes back, whatever is hidden of the pending.
        var shown = Shown(Whole with { Settled = 0, Unread = 20, Open = 20, PendingToldAlike = false, Excluded = Out(("neither", 28)) });

        Assert.Equal((null, null), Pending(shown));
        Assert.Equal((70, null), (shown.Resolved, Assert.Single(Rows(shown)).Items));
    }

    [Fact]
    public void OpinionsNotGivenAreRefused() => Assert.Throws<ArgumentNullException>("given", () => ReadinessDisclosure.Of(null!, Limit));

    [Fact]
    public void MissingInAllIsWeighedBetweenOpinions()
    {
        // Each part changed by the limit, and the two together by one.
        var before = Whole with { Unread = 20, Partial = 30 };

        Assert.Equal((null, null), Pending(Shown(before, Whole with { Unread = 30, Partial = 21 })));
        Assert.Equal((55, 0), Pending(Shown(before, Whole with { Unread = 30, Partial = 25 })));
    }

    [Fact]
    public void AllLeftOutAreWeighedBetweenOpinions()
    {
        // The progress told 307 items with their text and then 298: with none of the 6 left out now, 301 and 298 are the items of the set.
        var fewer = Shown(Of(301) with { Excluded = Out(("emptied", 5), ("neither", 6)) }, Of(298) with { Excluded = Out(("emptied", 14)) });
        var alike = Shown(Of(0) with { Open = 10, Excluded = Out(("neither", 10)) }, Of(0) with { Open = 10, Excluded = Out(("reason:x", 9)) });

        Assert.Equal([("neither", null)], Rows(fewer));
        Assert.Equal((null, null), (fewer.Items, fewer.ExcludedInAll));
        Assert.Equal([("neither", null), ("reason:x", 9)], Rows(alike));
        Assert.Equal((null, null), (alike.Items, alike.ExcludedInAll));
    }

    [Fact]
    public void CountThatFellToNoneIsHiddenWhenItGivesAnotherBack()
    {
        // The progress tells 306 decided and then 299: less the 5 resolved and then none, the settled would be 301 and 299.
        var shown = Shown(Of(301) with { Resolved = 5 }, Of(299));

        Assert.Null(shown.Resolved);
    }

    [Fact]
    public void CountHiddenForBeingSmallStaysHidden()
    {
        // The progress told 910 decided both times: 900 and 10 left out now would tell that 4 were left out then.
        var shown = Shown(Of(906) with { Excluded = Out(("neither", 4)) }, Of(900) with { Excluded = Out(("neither", 10)) });

        Assert.Equal([("neither", null)], Rows(shown));
        Assert.Null(shown.Items);
    }

    [Fact]
    public void ReasonsWithTheirTextAreWeighedTogetherAndAgainstTheItems()
    {
        // 6 of a reason and then 7 of another; and 6 items of the set and then 8, which the progress less the reasons would give.
        var reasons = Shown(Of(900) with { Resolved = 70, Excluded = Out(("emptied", 9), ("reason:x", 6)) }, Of(880) with { Resolved = 70, Excluded = Out(("emptied", 28), ("neither", 7)) });
        var items = Shown(Of(0) with { Resolved = 6, Excluded = Out(("emptied", 7), ("neither", 7)) }, Of(0) with { Partial = 8, Excluded = Out(("emptied", 7)) });

        Assert.Equal([("neither", 7), ("reason:x", null)], Rows(reasons));
        Assert.Equal([("neither", null)], Rows(items));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(20)]
    public void HiddenPendingCoverNoOther(int unread)
    {
        // The progress gives the 6 open away, whether readings lack or not: of the 47 that diverged, with the 40 told, the one resolved would come back.
        var shown = Shown(Of(300) with { Unread = unread, Open = 6, Resolved = 1, Excluded = Out(("neither", 40)) });

        Assert.Null(shown.Resolved);
        Assert.Equal([("neither", null)], Rows(shown));
    }

    [Fact]
    public void HiddenPendingTakeNoReasonThatGivesNothingBack() =>
        Assert.Equal([("neither", 6)], Rows(Shown(Of(300) with { Unread = 3, Open = 6, Excluded = Out(("neither", 6)) })));

    [Fact]
    public void HiddenPendingTakeTheResolvedWhenNothingElseIsThere()
    {
        // The progress tells 6 items: with the 5 resolved told, the one half read would come back.
        var shown = Shown(Of(0) with { Partial = 1, Resolved = 5 });

        Assert.Equal((null, null), Pending(shown));
        Assert.Null(shown.Resolved);
    }

    [Fact]
    public void FewDecidedOrFewItemsAreNeverTold()
    {
        Assert.Equal((null, null), Pending(Shown(Of(0) with { Excluded = Out(("neither", 3)) })));
        Assert.Null(Shown(Of(3)).Items);
    }

    [Fact]
    public void WhatOneSumHidesIsWeighedAgainInTheOthers()
    {
        // The small settled hide the reason with the resolved, and these then hide the open, of a sum already weighed.
        var shown = Shown(Of(0) with { Excluded = Out(("neither", 12)) }, Of(2) with { Open = 8, Resolved = 9, Excluded = Out(("emptied", 20), ("neither", 7)) });

        Assert.Equal((null, null), Pending(shown));
        Assert.Null(shown.Resolved);
        Assert.Equal([("neither", null)], Rows(shown));
    }

    [Fact]
    public void CountThatChangedByAFewSinceAnyOpinionIsHidden()
    {
        var first = Whole with { Open = 20, Excluded = Out(("neither", 10), ("reason:x", 28)) };
        var second = Whole with { Open = 12, Resolved = 75, Excluded = Out(("neither", 10), ("reason:x", 28)) };
        var third = Whole with { Open = 17, Resolved = 72, Excluded = Out(("neither", 12), ("reason:x", 28)) };

        var shown = Shown(first, second, third);

        Assert.Equal((null, null), Pending(shown));
        Assert.Equal((null, null), (shown.Resolved, shown.Items));
        Assert.Equal([("neither", null), ("reason:x", null)], Rows(shown));
        Assert.Equal((0, 12), Pending(Shown(first, second)));
    }

    [Fact]
    public void ReasonGoneSinceAnotherOpinionIsStillWeighed() =>
        Assert.Equal([("neither", null), ("reason:x", null)], Rows(Shown(Whole with { Excluded = Out(("neither", 3), ("reason:x", 28)) }, Whole with { Excluded = Out(("reason:x", 28)) })));

    // What was held back when the opinion was given, by how far.
    [Theory]
    [InlineData(0, 6, 7, 70, 983, 28)]
    [InlineData(1, 6, 7, null, null, 28)]
    [InlineData(2, 6, 7, null, null, null)]
    [InlineData(3, null, null, null, null, null)]
    public void WhatTheOpinionHeldBackStaysHidden(int held, int? missing, int? open, int? resolved, int? items, int? leftOut)
    {
        var shown = Shown(Whole with { Unread = 6, Open = 7, Held = held, Excluded = Out(("emptied", 12), ("reason:x", 28)) });

        Assert.Equal((missing, open), Pending(shown));
        Assert.Equal((resolved, items), (shown.Resolved, shown.Items));
        Assert.Equal([("reason:x", leftOut)], Rows(shown));
    }

    private static ReadinessCounts Of(int settled) => Whole with { Settled = settled, Resolved = 0 };

    private static ShownReadiness Shown(params ReadinessCounts[] given) => ReadinessDisclosure.Of(given, Limit);

    private static Dictionary<string, int> Out(params (string Reason, int Items)[] reasons) => reasons.ToDictionary(reason => reason.Reason, reason => reason.Items);

    private static (int? Missing, int? Open) Pending(ShownReadiness shown) => (shown.Missing, shown.Open);

    private static IEnumerable<(string Reason, int? Items)> Rows(ShownReadiness shown) => shown.Excluded.Select(reason => (reason.Key, reason.Value));
}
