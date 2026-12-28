using Core.Persistence.Content.Campaigning;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>What keeps a declaration from opening a campaign: each point by itself, each limit on both sides, and all of them together in the order the form asks.</summary>
public sealed class CampaignRuleTests
{
    private static readonly CampaignGround Ground = new(new CampaignSetting("zqx-1", Suggests: true), [new(1, "zqx-pessoa-1"), new(2, "zqx-pessoa-2")], 3, AnotherOpen: false) { ItemsDigest = "zqx-resumo" };

    private static readonly CampaignDeclaration Whole = new()
    {
        Form = "comment",
        People = [1, 2],
        PairPercent = 20,
        RepeatPercent = 5,
        RepeatDays = 7,
        CountsCategories = true,
        Suggestion = true,
        Stop = CampaignStop.AllDecided,
        FloorPercent = 70,
    };

    [Fact]
    public void GroundWhoseItemsWereNotDigestedTellsNoDigest() => Assert.Empty(new CampaignGround(Ground.Setting, [], 0, AnotherOpen: false).ItemsDigest);

    [Fact]
    public void WholeDeclarationHasNoDefect() => Assert.Empty(CampaignRule.DefectsOf(Whole, Ground));

    [Fact]
    public void EmptyDeclarationNamesEveryPointInTheOrderOfTheForm() =>
        Assert.Equal(
            [
                CampaignDefect.FormMissing, CampaignDefect.PeopleMissing, CampaignDefect.PairPercent, CampaignDefect.Floor, CampaignDefect.RepeatPercent, CampaignDefect.RepeatDays,
                CampaignDefect.DivergenceMissing, CampaignDefect.SuggestionMissing, CampaignDefect.StopMissing
            ],
            CampaignRule.DefectsOf(new CampaignDeclaration(), Ground));

    [Fact]
    public void EachPointIsNamedByItself()
    {
        Assert.Equal([CampaignDefect.FormMissing], CampaignRule.DefectsOf(Whole with { Form = "zqx-forma" }, Ground));
        Assert.Equal([CampaignDefect.LabeledSequence], CampaignRule.DefectsOf(Whole with { Form = "labeled_sequence" }, Ground));
        Assert.Equal([CampaignDefect.PersonNotAnnotating], CampaignRule.DefectsOf(Whole with { People = [1, 3] }, Ground));
        Assert.Equal([CampaignDefect.StopDateMissing], CampaignRule.DefectsOf(Whole with { Stop = CampaignStop.OnDate }, Ground));
    }

    [Fact]
    public void WhatTheDomainLacksIsNamed()
    {
        Assert.Equal([CampaignDefect.AnotherOpen], CampaignRule.DefectsOf(Whole, Ground with { AnotherOpen = true }));
        Assert.Equal([CampaignDefect.TaxonomyMissing], CampaignRule.DefectsOf(Whole, Ground with { Setting = new CampaignSetting(TaxonomyVersion: null, Suggests: true) }));
        Assert.Equal([CampaignDefect.NoItems], CampaignRule.DefectsOf(Whole, Ground with { Items = 0 }));
    }

    [Fact]
    public void WhatChangedSinceTheReviewIsNamed()
    {
        var reviewed = Whole with { Reviewed = new CampaignReviewed("zqx-1", "zqx-resumo") };

        Assert.Empty(CampaignRule.DefectsOf(reviewed, Ground));
        Assert.Equal([CampaignDefect.TaxonomyChanged], CampaignRule.DefectsOf(reviewed, Ground with { Setting = new CampaignSetting("zqx-2", Suggests: true) }));
        Assert.Equal([CampaignDefect.ItemsChanged], CampaignRule.DefectsOf(reviewed, Ground with { ItemsDigest = "zqx-outro" }));
    }

    [Fact]
    public void WhatIsGoneSinceTheReviewIsNamedAsMissingAndNotAsChanged()
    {
        var reviewed = Whole with { Reviewed = new CampaignReviewed("zqx-1", "zqx-resumo") };

        Assert.Equal([CampaignDefect.TaxonomyMissing], CampaignRule.DefectsOf(reviewed, Ground with { Setting = new CampaignSetting(TaxonomyVersion: null, Suggests: true) }));
        Assert.Equal([CampaignDefect.NoItems], CampaignRule.DefectsOf(reviewed, Ground with { Items = 0, ItemsDigest = "zqx-outro" }));
    }

    [Theory]
    [InlineData("conversation")]
    [InlineData("comment")]
    [InlineData("document")]
    public void EveryOtherFormOpens(string form) => Assert.Empty(CampaignRule.DefectsOf(Whole with { Form = form }, Ground));

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    public void SharesAndFloorTakeFromZeroToAHundred(int typed) =>
        Assert.Empty(CampaignRule.DefectsOf(Whole with { PairPercent = typed, RepeatPercent = typed, FloorPercent = typed }, Ground));

    [Theory]
    [InlineData(-1)]
    [InlineData(101)]
    public void SharesAndFloorRefuseWhatIsOutside(int typed)
    {
        Assert.Equal([CampaignDefect.PairPercent], CampaignRule.DefectsOf(Whole with { PairPercent = typed }, Ground));
        Assert.Equal([CampaignDefect.RepeatPercent], CampaignRule.DefectsOf(Whole with { RepeatPercent = typed }, Ground));
        Assert.Equal([CampaignDefect.Floor], CampaignRule.DefectsOf(Whole with { FloorPercent = typed }, Ground));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(365)]
    public void AnItemGoesBackFromTheNextDayToAYearLater(int typed) =>
        Assert.Empty(CampaignRule.DefectsOf(Whole with { RepeatDays = typed }, Ground));

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(366)]
    public void AnItemDoesNotGoBackOutsideTheYear(int typed) =>
        Assert.Equal([CampaignDefect.RepeatDays], CampaignRule.DefectsOf(Whole with { RepeatDays = typed }, Ground));

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    public void DaysAreAskedForOnlyWhenAnItemGoesBack(int? typed)
    {
        Assert.Empty(CampaignRule.DefectsOf(Whole with { RepeatPercent = 0, RepeatDays = typed }, Ground));
        Assert.Equal([CampaignDefect.RepeatDays], CampaignRule.DefectsOf(Whole with { RepeatPercent = 1, RepeatDays = typed }, Ground));
        Assert.Equal([CampaignDefect.RepeatPercent, CampaignDefect.RepeatDays], CampaignRule.DefectsOf(Whole with { RepeatPercent = null, RepeatDays = typed }, Ground));
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(1, true)]
    [InlineData(365, true)]
    [InlineData(366, false)]
    public void DaysTypedWhereNothingGoesBackAreHeldToTheYear(int typed, bool fit) =>
        Assert.Equal(fit ? [] : [CampaignDefect.RepeatDays], CampaignRule.DefectsOf(Whole with { RepeatPercent = 0, RepeatDays = typed }, Ground));

    [Fact]
    public void OnePersonOpensOnlyWithNothingReadByTwo()
    {
        var alone = Whole with { People = [2, 2] };

        Assert.Equal([CampaignDefect.PairNeedsTwoPeople], CampaignRule.DefectsOf(alone with { PairPercent = 1 }, Ground));
        Assert.Empty(CampaignRule.DefectsOf(alone with { PairPercent = 0 }, Ground));
    }

    [Theory]
    [InlineData(33, true)]
    [InlineData(34, false)]
    public void PairsAreRefusedOnlyPastTheLargestShareThatTwoPeopleCanRead(int typed, bool opens) =>
        Assert.Equal(opens ? [] : [CampaignDefect.TooFewToPair], CampaignRule.DefectsOf(Whole with { PairPercent = typed }, Ground with { LargestShare = 33 }));

    [Fact]
    public void LackOfItemsForThePairsIsNamedOnlyWhereThereAreItemsAndTwoPeople()
    {
        var nothingToPair = Ground with { LargestShare = 0 };

        Assert.Equal([CampaignDefect.NoItems], CampaignRule.DefectsOf(Whole, nothingToPair with { Items = 0 }));
        Assert.Equal([CampaignDefect.PairNeedsTwoPeople], CampaignRule.DefectsOf(Whole with { People = [1] }, nothingToPair));
        Assert.Empty(CampaignRule.DefectsOf(Whole with { PairPercent = 0 }, nothingToPair));
    }

    [Fact]
    public void SuggestionNeedsItsMechanismOnlyWhenShown()
    {
        var without = Ground with { Setting = new CampaignSetting("zqx-1", Suggests: false) };

        Assert.Equal([CampaignDefect.SuggestionWithoutMechanism], CampaignRule.DefectsOf(Whole, without));
        Assert.Empty(CampaignRule.DefectsOf(Whole with { Suggestion = false }, without));
    }

    [Fact]
    public void AnyOneOfTheDivergencesIsEnough()
    {
        var none = Whole with { CountsCategories = false };

        Assert.Equal([CampaignDefect.DivergenceMissing], CampaignRule.DefectsOf(none, Ground));
        Assert.Empty(CampaignRule.DefectsOf(none with { CountsPrincipal = true }, Ground));
        Assert.Empty(CampaignRule.DefectsOf(none with { CountsAxes = true }, Ground));
    }

    [Fact]
    public void StopIsReachedOnItsDayOrWithNothingLacking()
    {
        var opened = new DateTimeOffset(2031, 3, 1, 0, 0, 0, TimeSpan.Zero);
        var dated = new Campaign(1, 1, "zqx-1", Whole with { Stop = CampaignStop.OnDate, StopOn = new DateOnly(2031, 3, 4) })
        {
            OpenedAt = opened,
            Progress = new CampaignProgress(2, 2),
        };
        var counted = new Campaign(1, 1, "zqx-1", Whole) { OpenedAt = opened, Progress = new CampaignProgress(2, 1) };

        Assert.False(dated.ReachedStop(opened.AddDays(3).AddTicks(-1)));
        Assert.True(dated.ReachedStop(opened.AddDays(3)));
        Assert.False((dated with { ClosedAt = opened }).ReachedStop(opened.AddDays(3)));
        Assert.False(counted.ReachedStop(opened));
        Assert.True((counted with { Progress = new CampaignProgress(2, 2) }).ReachedStop(opened));

        // What lacked when it was closed stands, whatever is counted later.
        Assert.False((counted with { ClosedAt = opened, LackedAtClosing = 1, Progress = new CampaignProgress(2, 2) }).ReachedStop(opened));
        Assert.True((counted with { ClosedAt = opened, LackedAtClosing = 0 }).ReachedStop(opened));
    }

    [Fact]
    public void DivergenceLeftToResolveKeepsTheStopFromBeingReached()
    {
        var opened = new DateTimeOffset(2031, 3, 1, 0, 0, 0, TimeSpan.Zero);
        var counted = new Campaign(1, 1, "zqx-1", Whole) { OpenedAt = opened, Progress = new CampaignProgress(2, 1, InDivergence: 1) };

        Assert.Equal(0, counted.Progress.Lacking);
        Assert.False(counted.ReachedStop(opened));
        Assert.False((counted with { ClosedAt = opened, LackedAtClosing = 0, DivergedAtClosing = true }).ReachedStop(opened));
    }
}
