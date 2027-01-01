namespace Core.Agreement.Tests;

/// <summary>When the set a campaign made is ready: every check has to pass, what was not checked does not, and no value of the agreement is asked for.</summary>
public sealed class ReadinessRuleTests
{
    private static readonly ReadinessItem Settled = new(1, 1) { Readers = 1, Decided = true };
    private static readonly ReadinessItem Open = new(2, 2) { Readers = 2, Decided = true, Diverged = true };

    [Fact]
    public void OpenDivergenceIsANo()
    {
        var opinion = Opinion(Settled, Open);

        Assert.False(opinion.IsReady);
        Assert.Equal((true, true, false, true, true), Checks(opinion));
        Assert.Equal((1, 1), (opinion.Counts.Open, opinion.Counts.Settled));
    }

    [Theory]
    [InlineData(1, 0, ItemReadiness.Unread)]
    [InlineData(2, 0, ItemReadiness.Unread)]
    [InlineData(2, 1, ItemReadiness.Partial)]
    public void ItemBelowTheMinimumIsANo(int asked, int readers, ItemReadiness state)
    {
        var below = new ReadinessItem(3, asked) { Readers = readers, Decided = readers > 0 };

        var opinion = Opinion(Settled, below);

        Assert.Equal(state, below.State);
        Assert.False(opinion.IsReady);
        Assert.Equal((true, false, true, true, true), Checks(opinion));
    }

    [Fact]
    public void ItemsWithNoReadingAndWithTooFewAddUp()
    {
        // One of each: they are two items below what was asked, and neither makes up for the other.
        var opinion = Opinion(Settled, new(2, 2), new(3, 2) { Readers = 1, Decided = true });

        Assert.Equal((1, 1), (opinion.Counts.Unread, opinion.Counts.Partial));
        Assert.Equal((true, false, true, true, true), Checks(opinion));
    }

    [Fact]
    public void ItemOfTheSetHasNoReasonToBeOut() =>
        Assert.Equal((ItemReadiness.Resolved, null), ((Open with { Chosen = true }).State, (Open with { Chosen = true, Reasons = ["falta-contexto"] }).Reason));

    [Fact]
    public void FactsNotGivenAreRefused() => Assert.Throws<ArgumentNullException>("facts", () => ReadinessRule.Of(null!));

    [Fact]
    public void EverythingCheckedIsAYes()
    {
        var opinion = Opinion(
            Settled,
            Settled with { Asked = 2, Readers = 2 },
            Open with { Chosen = true },
            Open with { Chosen = false },
            Open with { Chosen = false, Reasons = ["falta-contexto"] },
            Settled with { Decided = false, Reasons = ["falta-contexto"] },
            Settled with { Decided = false, Reasons = ["falta-contexto", "ilegivel"] },
            Settled with { Readers = 0, IsEmptied = true });

        Assert.True(opinion.IsReady);
        Assert.Equal((2, 1), (opinion.Counts.Settled, opinion.Counts.Resolved));
        Assert.Equal([("emptied", 1), ("neither", 1), ("reason:falta-contexto", 2), ("several", 1)], opinion.Counts.Excluded.Select(reason => (reason.Key, reason.Value)));
    }

    [Fact]
    public void LowAgreementIsStillAYes()
    {
        // Every item read by two diverged, and the arbitration chose: nothing coincided and the set is ready all the same.
        var opinion = Opinion([.. Enumerable.Range(1, 20).Select(id => Open with { Id = id, Chosen = true })]);

        Assert.True(opinion.IsReady);
        Assert.Equal(20, opinion.Counts.Resolved);
    }

    [Fact]
    public void CheckThatCouldNotBeMadeIsANo()
    {
        var checkedAll = new ReadinessFacts(true, [Settled], true);

        Assert.True(ReadinessRule.Of(checkedAll).IsReady);
        Assert.Equal((false, true, true, true, true), Checks(ReadinessRule.Of(checkedAll with { Closed = null })));
        Assert.Equal((true, true, true, true, false), Checks(ReadinessRule.Of(checkedAll with { Measured = null })));
        Assert.Equal((true, false, false, false, true), Checks(ReadinessRule.Of(checkedAll with { Items = null })));
        Assert.Equal((true, false, false, false, true), Checks(ReadinessRule.Of(checkedAll with { Items = [] })));
        Assert.Equal((true, false, false, false, true), Checks(ReadinessRule.Of(checkedAll with { Items = [Settled with { IsEmptied = true }] })));
    }

    [Fact]
    public void CampaignOpenAndMeasurementOfAnotherBaseAreNos()
    {
        Assert.Equal((false, true, true, true, true), Checks(ReadinessRule.Of(new ReadinessFacts(false, [Settled], true))));
        Assert.Equal((true, true, true, true, false), Checks(ReadinessRule.Of(new ReadinessFacts(true, [Settled], false))));
    }

    [Fact]
    public void OneCheckAloneIsEnoughForANo()
    {
        var ready = Opinion(Settled);

        Assert.True(ready.IsReady);
        Assert.False((ready with { Closed = false }).IsReady);
        Assert.False((ready with { EveryReading = false }).IsReady);
        Assert.False((ready with { NoneOpen = false }).IsReady);
        Assert.False((ready with { EveryReason = false }).IsReady);
        Assert.False((ready with { Measured = false }).IsReady);
    }

    [Fact]
    public void ItemLeftOutWithNoReasonIsANo()
    {
        var opinion = Opinion(Settled, Settled with { Decided = false });

        Assert.Equal((true, true, true, false, true), Checks(opinion));
        Assert.Equal([(ReadinessCounts.Unstated, 1)], opinion.Counts.Excluded.Select(reason => (reason.Key, reason.Value)));
    }

    [Fact]
    public void ItemWithoutItsTextIsEmptiedWhateverWasRecordedOfIt() =>
        Assert.Equal((ItemReadiness.Excluded, ReadinessItem.Emptied), ((Open with { IsEmptied = true }).State, (Open with { IsEmptied = true }).Reason));

    [Fact]
    public void WhatTheProgressTellsIsComparedToWhatIsCounted()
    {
        // Three items with text: one settled, one waiting another reading and one in divergence.
        ReadinessItem[] items = [Settled, Open, new(3, 2) { Readers = 1 }, new(4, 1) { IsEmptied = true }];
        (bool Pending, bool Items) Alike(long decided, long waiting, long all)
        {
            var counts = ReadinessRule.Of(new ReadinessFacts(true, items, true) { Told = new ToldProgress(decided, waiting, all) }).Counts;
            return (counts.PendingToldAlike, counts.ItemsToldAlike);
        }

        Assert.Equal((true, true), Alike(1, 1, 3));
        Assert.Equal((false, true), Alike(2, 1, 3));
        Assert.Equal((false, true), Alike(1, 0, 3));
        Assert.Equal((false, false), Alike(1, 1, 4));
        var untold = Opinion(items).Counts;
        Assert.Equal((false, false), (untold.PendingToldAlike, untold.ItemsToldAlike));
    }

    [Fact]
    public void OpinionComesBackFromItsText()
    {
        var given = ReadinessRule.Of(new ReadinessFacts(true, [Settled, Open, Settled with { Decided = false, Reasons = ["falta-contexto"] }], false) { Told = new ToldProgress(2, 0, 3), ReadTwice = 9 });

        var text = given.ToText();
        var back = Readiness.Parse(text);

        Assert.Matches("^\\{[]\\[{}A-Za-z0-9_.,:\"-]*\\}$", text);
        Assert.DoesNotContain("ready", text, StringComparison.Ordinal);
        Assert.Equal(Checks(given), Checks(back));
        Assert.Equal(given.Counts.Excluded, back.Counts.Excluded);
        Assert.Equal(given.Counts with { Excluded = back.Counts.Excluded }, back.Counts);
        Assert.Equal("The text is of no opinion.", Assert.Throws<System.Text.Json.JsonException>(() => Readiness.Parse("null")).Message);
    }

    [Fact]
    public void OpinionSaysThatItLeavesTheChosenThatDidNotDecideOutAndOneWithoutTheMarkDoesNot()
    {
        const string Mark = "\"leaves_chosen_out\":true,";
        var text = Opinion(Settled).ToText();

        Assert.Contains(Mark, text, StringComparison.Ordinal);
        Assert.True(Readiness.Parse(text).Counts.LeavesChosenOut);
        Assert.False(Readiness.Parse(text.Replace(Mark, string.Empty, StringComparison.Ordinal)).Counts.LeavesChosenOut);
    }

    private static Readiness Opinion(params ReadinessItem[] items) => ReadinessRule.Of(new ReadinessFacts(true, items, true));

    private static (bool Closed, bool Readings, bool Divergences, bool Reasons, bool Measured) Checks(Readiness opinion) =>
        (opinion.Closed, opinion.EveryReading, opinion.NoneOpen, opinion.EveryReason, opinion.Measured);
}
