namespace Core.Tests.Properties.Measuring;

/// <summary>What is known not to be hidden is told from a leak only when it is all that was found.</summary>
public sealed class ScreensReadTests
{
    private const double Moment = 1;

    // Of the few found, below zero the ones that only say nobody else is among a few already told; then what the screens give back taken together, taken apart, and by a yes.
    [Theory]
    [Trait("Kind", "Property")]
    [InlineData(nameof(PassedOver.StillTheSameFew), new long[] { -2 }, new long[] { 2 }, new long[0], new long[0])]
    [InlineData(nameof(PassedOver.None), new long[] { -2, 1 }, new long[] { 1 }, new long[0], new long[0])]
    [InlineData(nameof(PassedOver.MomentsMixed), new long[] { -2, 1 }, new long[] { -2 }, new long[] { -2 }, new long[0])]
    [InlineData(nameof(PassedOver.None), new long[] { 2 }, new long[0], new long[0], new long[0])]
    [InlineData(nameof(PassedOver.AlreadyByAYes), new long[] { -2, 1 }, new long[0], new long[] { 1 }, new long[] { 1 })]
    [InlineData(nameof(PassedOver.None), new long[] { 1 }, new long[0], new long[] { 1 }, new long[0])]
    [InlineData(nameof(PassedOver.None), new long[] { 1 }, new long[0], new long[] { 1 }, new long[] { 2 })]
    [InlineData(nameof(PassedOver.AlreadyByAYes), new long[] { 2 }, new long[0], new long[] { 2 }, new long[] { 2 })]
    [InlineData(nameof(PassedOver.AlreadyByAYes), new long[] { 2 }, new long[0], new long[0], new long[] { 2 })]
    public void LeakAmongWhatIsKnownIsStillALeak(string kind, long[] found, long[] together, long[] apart, long[] byAYes)
    {
        Queue<long[]> tried = new([together, apart, byAYes]);

        var read = ScreensRead.KindOf(GivenBackOf(found), Told, OpinionAlone, Moment, _ => GivenBackOf(tried.Dequeue()), NoneLeaks);

        Assert.Equal(kind, read.ToString());
    }

    // The yes gave the item of one person, and the sums give the one of two: as many, and not the same.
    [Theory]
    [Trait("Kind", "Property")]
    [InlineData(nameof(PassedOver.AlreadyByAYes), false)]
    [InlineData(nameof(PassedOver.None), true)]
    public void AsManyItemsOtherThanTheOnesOfTheYesAreALeak(string kind, bool others)
    {
        var alone = new Standing(OfTwo: false, Stage: 0, Undecided: false, Diverged: false, Repeated: false, Reason: 0);
        DrawnItem[] items = [new(alone, 0, 0, 0), new(alone with { OfTwo = true }, 0, 0, 0)];
        GivenBack[] given = [OneOf(ofTwo: false)], found = [OneOf(ofTwo: others)];
        Queue<GivenBack[]> tried = new([[], found, given]);

        var read = ScreensRead.KindOf(found, Told, new DrawnCampaign(items, EveryoneTwice: false, [(Moment, Visited.Opinion)]), Moment, _ => tried.Dequeue(), NoneLeaks);

        Assert.Equal(kind, read.ToString());

        static GivenBack OneOf(bool ofTwo) => GivenBackOf([1])[0] with { Terms = [(new ToldNumber("decided", Moment, item => item.OfTwo == ofTwo, 1, Weighed: false), 1)] };
    }

    // The moment of the yes does not say whether a screen told it before: one of the very moment of the last may have come before it.
    [Theory]
    [Trait("Kind", "Property")]
    [InlineData(true)]
    [InlineData(false)]
    public void OnlyTheYesOfAScreenBeforeIsStillLookedFor(bool before)
    {
        List<IReadOnlyList<ToldNumber>> tried = [];
        ToldNumber yes = new("opinion open", Moment, item => item.Open, 0, Weighed: false) { IsYes = true, Settled = true, ToldBefore = before };

        _ = ScreensRead.KindOf(GivenBackOf([1]), [yes], OpinionAlone, Moment, numbers =>
        {
            tried.Add(numbers);
            return tried.Count == 2 ? GivenBackOf([1]) : [];
        }, NoneLeaks);

        Assert.Equal(before ? [false] : [], tried[2].Select(number => number.Settled));
    }

    [Fact]
    [Trait("Kind", "Property")]
    public void ProgressReadWithTheOpinionIsTakenApartAsTheOneBefore()
    {
        List<IReadOnlyList<ToldNumber>> tried = [];

        _ = ScreensRead.KindOf(GivenBackOf([1]), Told, OpinionAlone, Moment, numbers =>
        {
            tried.Add(numbers);
            return [];
        }, NoneLeaks);

        Assert.Equal([("decided", 0d), ("opinion ready", 1d)], tried[1].Select(number => (number.Name, number.Moment)));
    }

    // Read by one person and emptied at half of the moment: only a first total told after it leaves it unseen.
    [Theory]
    [Trait("Kind", "Property")]
    [InlineData(nameof(PassedOver.EmptiedUnseen), Moment)]
    [InlineData(nameof(PassedOver.None), Moment / 4)]
    [InlineData(nameof(PassedOver.None), null)]
    public void ItemEmptiedIsUnseenOnlyBeforeTheFirstTotalTold(string kind, double? firstTotal)
    {
        var emptied = new DrawnItem(default, 0, 0, 0) { Emptied = Moment / 2 };

        var known = ScreensRead.KindOf(GivenBackOf([2]), Told, OpinionAlone with { Items = [emptied] }, firstTotal, _ => [], NoneLeaks);

        Assert.Equal(kind, known.ToString());
    }

    // Read by one person and emptied before the first total: it is the cause only when, without it, the screens leak nothing.
    [Theory]
    [Trait("Kind", "Property")]
    [InlineData(nameof(PassedOver.EmptiedUnseen), false)]
    [InlineData(nameof(PassedOver.None), true)]
    public void EmptiedItemOnlyExplainsWhatDoesNotComeWithoutIt(string kind, bool leaksWithoutIt)
    {
        var read = new DrawnItem(default, 0, 0, 0);
        List<DrawnItem> left = [];

        var known = ScreensRead.KindOf(GivenBackOf([2]), Told, OpinionAlone with { Items = [read, read with { Emptied = Moment / 2 }] }, Moment, _ => [], without =>
        {
            left.AddRange(without.Items);
            return leaksWithoutIt;
        });

        Assert.Equal(kind, known.ToString());
        Assert.Equal([read], left);
    }

    // Of 60 read twice, 4 diverged and 56 are decided: the 4 left are the same 4, and that none of them was resolved is news.
    [Fact]
    [Trait("Kind", "Property")]
    public void FewDivergencesToldToBeAllOpenAreNotStillTheSameFew()
    {
        ToldNumber[] numbers =
        [
            new("read twice", Moment, item => item.Twice, 60, Weighed: false),
            new("decided", Moment, item => item.Decided, 56, Weighed: false),
            new("diverged", Moment, item => item.Measured && item.Diverged, 4, Weighed: true) { Settled = true },
            new("undecided", Moment, item => item.LeftUndecided, 0, Weighed: true) { Settled = true },
            new("repeated", Moment, item => item.StoodFor, 0, Weighed: true) { Settled = true },
        ];

        var found = ScreensAttack.Of(numbers, everyoneTwice: true, limit: 5, terms: 2);

        Assert.Equal([(4, false)], found.Select(one => (one.Told, one.StillTheSameFew)));
    }

    [Fact]
    [Trait("Kind", "Property")]
    public void MoreNumbersThanTheKeyOfAWayHoldsAreRefused()
    {
        ToldNumber[] numbers = [.. Enumerable.Repeat(Told[1] with { Told = 9 }, 64)];

        Assert.Empty(ScreensAttack.Of(numbers, everyoneTwice: true, limit: 5, terms: 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => ScreensAttack.Of([.. numbers, numbers[0]], everyoneTwice: true, limit: 5, terms: 1));
    }

    private static bool NoneLeaks(DrawnCampaign without) => false;

    private static ToldNumber[] Told => [new("opinion ready", Moment, item => item.Decided, 1, Weighed: false), new("decided", Moment, item => item.Decided, 1, Weighed: false)];

    private static DrawnCampaign OpinionAlone => new([], EveryoneTwice: true, [(Moment, Visited.Opinion)]);

    private static GivenBack[] GivenBackOf(long[] told) => [.. told.Select(one => new GivenBack(string.Empty, Math.Abs(one), New: Math.Abs(one), StillTheSameFew: one < 0))];
}
