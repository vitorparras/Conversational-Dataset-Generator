namespace Core.Agreement.Tests;

/// <summary>What may be told of a measurement: nothing small, nothing that changed little and nothing that gives either back (docs/requisitos/016-metricas-recalculaveis.md).</summary>
public sealed class MeasurementDisclosureTests
{
    private const int Limit = 5;
    private static readonly ShownResult Small = new(null, null, Concealment.Small);
    private static readonly ShownResult Together = new(null, null, Concealment.Together);

    [Fact]
    public void SmallCellHidesTheRateAndTheTotal()
    {
        // Twenty items on "a", eight on "b" and two on "c": what is hidden adds up to the limit only with "b" in it.
        var shown = Shown([.. Items(1, 20, "a", "a"), .. Items(21, 8, "b", "b"), .. Items(29, 2, "c", "c")]);

        Assert.Equal([("a", new ShownResult(Fraction.Of(1, 1), 20, Concealment.None)), ("b", Together), ("c", Together)], shown.Categories.Select(row => (row.Codes[0], row.Result)));
        Assert.Equal(
            [("P1", "a", 20), ("P1", "b", null), ("P1", "c", null), ("P2", "a", 20), ("P2", "b", null), ("P2", "c", null)],
            shown.Uses.Select(row => (row.Codes[0], row.Codes[1], row.Result.Items)));
    }

    [Fact]
    public void CountOfTheLimitAndCountOfNoneAreShown()
    {
        var shown = Shown([.. Items(1, 20, "a", "a"), .. Items(21, Limit, "b", "b")], "a", "b", "c");

        Assert.Equal([20, Limit, 0], shown.Categories.Select(row => row.Result.Items));
    }

    [Fact]
    public void FewLeftOutOfThePrincipalHideItsBase()
    {
        var shown = Shown([.. Items(1, 20, "a", "a"), .. Items(21, 2, "a", "a").Select((reading, index) => reading with { PrincipalDerived = index % 2 == 0 })]);

        Assert.Equal((Together, Together, Together), (shown.ChosenAgainstTied, shown.Principal, Assert.Single(shown.Pairs).Result));
        Assert.Null(shown.Pairs[0].BeyondChance);
        Assert.Equal(22, shown.Total.Items);
    }

    [Fact]
    public void PairWithEnoughStaysHiddenWithTheSmallOne()
    {
        var shown = Shown(
        [
            .. Items(1, 20, "a", "b"), .. Items(21, 9, "a", "a"), .. Items(30, 7, "a", "a").Select(reading => reading.Person == "P2" ? reading with { Person = "P3" } : reading),
            .. Items(37, 3, "a", "a").Select(reading => reading.Person == "P1" ? reading with { Person = "P3" } : reading),
        ]);

        Assert.Equal([("P1", "P2", 29), ("P1", "P3", null), ("P2", "P3", null)], shown.Pairs.Select(row => (row.Codes[0], row.Codes[1], row.Result.Items)));
    }

    [Fact]
    public void HiddenOfAKnownSumDoNotSayWhichIsTheSmallOne()
    {
        // The two hidden pairs add up to six: told apart as small and as enough, they could only be one and five.
        var shown = Shown(
        [
            .. Items(1, 29, "a", "a"), .. Items(30, 5, "a", "a").Select(reading => reading.Person == "P2" ? reading with { Person = "P3" } : reading),
            .. Items(35, 1, "a", "a").Select(reading => reading.Person == "P1" ? reading with { Person = "P3" } : reading),
        ]);

        Assert.Equal([29, null, null], shown.Pairs.Select(row => row.Result.Items));
        Assert.Equal([Together, Together], shown.Pairs.Skip(1).Select(row => row.Result));

        // Three people are enough for what one of them read, less the pair told, to give the hidden one.
        Assert.Equal([Together, Together, Together], shown.Uses.Select(row => row.Result));
    }

    [Fact]
    public void SmallPairHidesWhatThePeopleInItUsed()
    {
        // The categories of a person add up to what they read: less the pairs that are told, they would give the hidden one back.
        var shown = Shown(
        [
            .. Items(1, 29, "a", "a"), .. Between(30, 5, "P1", "P3"), .. Between(35, 1, "P2", "P3"), .. Between(36, 40, "P4", "P5"),
        ]);

        Assert.Equal([29, null, null, 40], shown.Pairs.Select(row => row.Result.Items));
        Assert.Equal([("P1", null), ("P2", null), ("P3", null), ("P4", 40), ("P5", 40)], shown.Uses.Select(row => (row.Codes[0], row.Result.Items)));
    }

    [Fact]
    public void FewLeftOutOfThePrincipalHideWhatEverybodyUsed()
    {
        // The first two read thirty-seven and their pair tells thirty-five: the two left out would be the difference.
        var shown = Shown(
        [
            .. Items(1, 29, "a", "a"), .. Items(30, 2, "a", "a").Select(reading => reading with { PrincipalDerived = reading.Person == "P1" }), .. Between(32, 10, "P3", "P4"),
            .. Items(42, 6, "b", "b"),
        ]);

        Assert.Equal([41, null], shown.Categories.Select(row => row.Result.Items));
        Assert.Equal([35, null], shown.Pairs.Select(row => row.Result.Items));
        Assert.All(shown.Uses, row => Assert.Equal(Together, row.Result));
    }

    [Fact]
    public void FewLeftOutOfThePrincipalHideTheSmallestCategoryOfTheOnlyTwoPeople()
    {
        ItemReading[] alike = [.. Items(1, 20, "a", "a"), .. Items(21, 10, "b", "b")];

        var shown = Shown([.. alike, .. Items(31, 2, "a", "a").Select(reading => reading with { PrincipalDerived = reading.Person == "P1" })]);

        // The kappa goes with the count, though it has a value here.
        Assert.Equal((Together, null), (Assert.Single(shown.Pairs).Result, shown.Pairs[0].BeyondChance));
        Assert.NotNull(Assert.Single(Shown(alike).Pairs).BeyondChance);

        // Of two people what each read is the base: one more category for each of the two left out would add up to two more than it.
        Assert.Equal([22, null], shown.Categories.Select(row => row.Result.Items));
        Assert.Equal([22, null, 22, null], shown.Uses.Select(row => row.Result.Items));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    public void FewLeftOutOfThePrincipalHideTheSmallestSwapAndThatThereIsNone(int exchanged)
    {
        // The items not agreed on, which the rate of all of them tells, less the ones exchanged would be the two left out.
        var shown = Shown(
        [
            .. Items(1, 20, "a", "a"), .. Items(21, exchanged, "a", "b"), .. Items(41, 2, "a", "a").Select(reading => reading.Person == "P1" ? reading with { Categories = ["a", "c"], PrincipalDerived = true } : reading),
        ]);

        Assert.Equal((Together, true), (shown.ChosenAgainstTied, shown.HidesSwaps));
        Assert.Empty(shown.Swaps);
    }

    [Fact]
    public void SmallUseOfOnePersonHidesTheNextCategoryOfEverybody()
    {
        // The first used "c" in six items and the second in three: only what is hidden of the second is small. The two others read as much, so nobody read about everything.
        var shown = Shown(
        [
            .. Items(1, 20, "a", "a"), .. Items(21, 8, "b", "b"), .. Items(29, 3, "c", "c"), .. Items(32, 3, "c", "b"), .. Between(35, 20, "P3", "P4"),
        ]);

        Assert.Equal([40, 11, 6], shown.Categories.Select(row => row.Result.Items));
        Assert.Equal([20, null, null, 20, null, null, 20, null, null, 20, null, null], shown.Uses.Select(row => row.Result.Items));
    }

    [Fact]
    public void SmallUseOfWhoReadEverythingHidesEveryUse()
    {
        // Nobody exchanged "a", so each used it in the fifteen items told; of the sixty-four, less these and the forty-five of "c", the second would have used "b" in four.
        var shown = Shown([.. Items(1, 15, "a", "a"), .. Items(16, 4, "b", "b"), .. Items(20, 36, "c", "c"), .. Items(56, 9, "b", "c")]);

        Assert.Equal([15, 13, 45], shown.Categories.Select(row => row.Result.Items));
        Assert.All(shown.Uses, row => Assert.Equal(Together, row.Result));
    }

    [Fact]
    public void SmallUseOfWhoLeftAFewUnreadHidesEveryUse()
    {
        // Each of the first two read seventy of the seventy-three: less the fifteen of "a" and the fifty-one of "c", the second would have used "b" in four.
        var shown = Shown(
        [
            .. Items(1, 15, "a", "a"), .. Items(16, 4, "b", "b"), .. Items(20, 39, "c", "c"), .. Items(59, 9, "b", "c"),
            .. Items(68, 6, "c", "c").Where(reading => reading.Person == (reading.Item < 71 ? "P1" : "P2")), .. Enumerable.Range(20, 20).Concat(Enumerable.Range(68, 6)).Select(item => Readings.Of(item, "P3", "c")),
        ]);

        Assert.Equal([15, 13, 54], shown.Categories.Select(row => row.Result.Items));
        Assert.Equal([67, 23, 23], shown.Pairs.Select(row => row.Result.Items));
        Assert.All(shown.Uses, row => Assert.Equal(Together, row.Result));
    }

    [Fact]
    public void SmallUseOfWhoHadReadEverythingBeforeHidesEveryUse()
    {
        // The first two read all sixty-four of the measurement before, and what they used is still the same after two others read twenty more.
        ItemReading[] first = [.. Items(1, 15, "a", "a"), .. Items(16, 4, "b", "b"), .. Items(20, 36, "c", "c"), .. Items(56, 9, "b", "c")];
        ItemReading[] more = [.. Items(65, 20, "c", "c").Select(reading => reading with { Person = reading.Person == "P1" ? "P3" : "P4" })];

        var shown = MeasurementDisclosure.Of([Measured(first), Measured([.. first, .. more])], Limit)!;

        Assert.Equal([15, 13, 65], shown.Categories.Select(row => row.Result.Items));
        Assert.All(shown.Uses, row => Assert.Equal(Together, row.Result));
    }

    [Fact]
    public void HiddenCategoryIsHiddenInWhatEachPersonUsed()
    {
        // By items, "d" is the next after "c"; by uses it would be "b", and the uses of "d" would give its items back.
        var shown = Shown([.. Items(1, 20, "a", "a"), .. Items(21, 5, "a", "b"), .. Items(26, 5, "b", "a"), .. Items(31, 9, "d", "d"), .. Items(40, 2, "c", "c")]);

        Assert.Equal([30, 10, null, null], shown.Categories.Select(row => row.Result.Items));
        Assert.Equal([25, 5, null, null, 25, 5, null, null], shown.Uses.Select(row => row.Result.Items));
    }

    [Fact]
    public void PrincipalThatChangedLittleHidesEveryPair()
    {
        var before = Measured([.. Between(1, 10, "P1", "P2"), .. Between(11, 20, "P3", "P4")]);
        var after = Measured(
        [
            .. Between(1, 16, "P1", "P2"), .. Between(17, 15, "P3", "P4"), .. Between(32, 10, "P1", "P2").Select(reading => reading with { PrincipalDerived = reading.Person == "P1" }),
        ]);

        var shown = MeasurementDisclosure.Of([before, after], Limit)!;

        // Each pair changed enough, but the two add up to the thirty of before and one more.
        Assert.Equal(Together, shown.Principal);
        Assert.Equal([Together, Together], shown.Pairs.Select(row => row.Result));
    }

    [Fact]
    public void RowThatOnlyTheMeasurementBeforeHadIsWeighed()
    {
        var before = Measured([.. Items(1, 20, "a", "a"), .. Items(21, 10, "b", "b"), .. Items(31, 3, "c", "a")]);
        var after = Measured([.. Items(1, 40, "a", "a"), .. Items(41, 30, "b", "b")]);

        var shown = MeasurementDisclosure.Of([before, after], Limit)!;

        Assert.Equal([("a", 40), ("b", null), ("c", null)], shown.Categories.Select(row => (row.Codes[0], row.Result.Items)));
        Assert.True(shown.HidesSwaps);
    }

    [Fact]
    public void SmallSwapIsSaidWithoutItsCategoriesAndTheRateStays()
    {
        var shown = Shown([.. Items(1, 24, "a", "a"), .. Items(25, 24, "b", "b"), .. Items(49, 2, "a", "b")]);

        Assert.Equal((Fraction.Of(48, 50), 50), (shown.Principal.Value, shown.Principal.Items));
        Assert.Empty(shown.Swaps);
        Assert.True(shown.HidesSwaps);
    }

    [Fact]
    public void SmallSwapTakesTheNextAlongAndTheMostFrequentComesFirst()
    {
        var shown = Shown([.. Items(1, 6, "a", "b"), .. Items(7, 20, "a", "c"), .. Items(27, 2, "b", "c"), .. Items(29, 30, "b", "d")]);

        Assert.Equal([("b", "d", 30), ("a", "c", 20)], shown.Swaps.Select(row => (row.Codes[0], row.Codes[1], row.Result.Items)));
        Assert.True(shown.HidesSwaps);
        Assert.False(Shown(Items(1, 6, "a", "b")).HidesSwaps);
    }

    [Fact]
    public void FewItemsWithoutAValueHideTheDimension()
    {
        ItemReading[] readings = [.. Items(1, 20, "a", "a").Select(reading => Toned(reading, reading.Item > 2)), .. Items(21, 10, "a", "a").Select(reading => Toned(reading, true))];

        Assert.Equal(Together, Assert.Single(Shown(readings).Dimensions).Result);
        Assert.Equal(30, Assert.Single(Shown([.. readings.Select(reading => Toned(reading, true))]).Dimensions).Result.Items);
    }

    [Fact]
    public void FewAcceptedHideWhatIsLeftWithoutThem()
    {
        var shown = Shown([.. Items(1, 20, "a", "a"), .. Items(21, 2, "a", "a").Select(reading => reading with { Provenance = ReadingProvenance.Accepted })]);

        Assert.Equal([Together, Together, Together], shown.WithoutAccepted);
        Assert.Equal(22, shown.Total.Items);
    }

    [Theory]
    [InlineData(6, 3, null, null)]
    [InlineData(3, 6, null, null)]
    [InlineData(3, 0, null, null)]
    [InlineData(6, 7, 6, 7)]
    [InlineData(6, 0, 6, 0)]
    public void UndecidedAndRepeatedAreToldTogetherOrNotAtAll(int undecided, int repeated, int? undecidedTold, int? repeatedTold)
    {
        var shown = Shown([.. Items(1, 20, "a", "a"), .. Alone(200, 2), .. Undecided(31, undecided), .. Repeated(41, repeated)]);

        Assert.Equal((Small, undecidedTold, repeatedTold), (shown.SingleReading, shown.Undecided.Items, shown.Replicated.Items));
        Assert.Equal(shown.Undecided.Concealment, shown.Replicated.Concealment);
    }

    [Fact]
    public void UndecidedThatChangedLittleHideTheRepeatedThatDidNot()
    {
        var before = Measured([.. Items(1, 20, "a", "a"), .. Undecided(100, 6), .. Repeated(200, 9)]);
        var after = Measured([.. Items(1, 30, "a", "a"), .. Undecided(100, 8), .. Repeated(200, 9)]);

        var shown = MeasurementDisclosure.Of([before, after], Limit)!;

        Assert.Equal((Together, Together), (shown.Undecided, shown.Replicated));
    }

    [Fact]
    public void FewReadAgainAreHiddenForThatPersonOnly()
    {
        var first = Items(1, 20, "a", "a");
        ItemReading[] again = [.. first.Where(reading => reading.Person == "P1" ? reading.Item <= 8 : reading.Item <= 3).Select(reading => reading with { SecondPass = true })];
        var measured = Measured([.. first, .. again], [], new Dictionary<string, int> { ["P1"] = 8, ["P2"] = 8 });

        var shown = MeasurementDisclosure.Of([measured], Limit)!;

        Assert.Equal([("P1", 8), ("P2", null)], shown.Consistency.Select(row => (row.Codes[0], row.Result.Items)));
    }

    [Fact]
    public void PersonWhoLeftOrArrivedIsWeighedFromZero()
    {
        var before = Measured([.. Between(1, 20, "P1", "P2"), .. Between(21, 8, "P1", "P9")]);
        ItemReading[] first = [.. Between(1, 40, "P1", "P2")];
        var after = Measured([.. first, .. first.Where(reading => reading is { Person: "P1", Item: <= Limit }).Select(reading => reading with { SecondPass = true })], [], new Dictionary<string, int> { ["P1"] = Limit });

        var shown = MeasurementDisclosure.Of([before, after], Limit)!;

        Assert.Equal([("P1", 40), ("P2", 40), ("P9", 0)], shown.Uses.Select(row => (row.Codes[0], row.Result.Items)));
        Assert.Equal(Limit, Assert.Single(shown.Consistency).Result.Items);
    }

    [Fact]
    public void BaseThatIsSmallTellsNothing()
    {
        Assert.Null(MeasurementDisclosure.Of([Measured(Items(1, Limit - 1, "a", "a"))], Limit));
        Assert.NotNull(MeasurementDisclosure.Of([Measured(Items(1, Limit, "a", "a"))], Limit));
        Assert.NotNull(MeasurementDisclosure.Of([Measured([])], Limit));
    }

    [Fact]
    public void ItemsMeasuredAreToldFromTheLimitUpWhateverTheyChanged()
    {
        var shown = MeasurementDisclosure.Of([Measured(Items(1, 50, "a", "a")), Measured(Items(1, 52, "a", "a"))], Limit)!;

        Assert.Equal((52, 52), (shown.Total.Items, shown.Partial.Items));
        Assert.Equal((Together, Together), (shown.Alpha, shown.Principal));
    }

    // Over a few items more, the coefficient would say of which categories they are.
    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    [InlineData(Limit - 1, false)]
    [InlineData(Limit, true)]
    public void CoefficientIsToldOnlyWhenTheBaseDidNotChangeLittle(int more, bool told)
    {
        ItemReading[] first = [.. Items(1, 20, "a", "a"), .. Items(21, 10, "b", "b"), .. Items(31, 10, "a", "b")];

        var shown = MeasurementDisclosure.Of([Measured(first), Measured([.. first, .. Items(41, more, "b", "b")])], Limit)!;

        Assert.Equal((40 + more, told ? 40 + more : null), (shown.Partial.Items, shown.Alpha.Items));
        Assert.Equal(told, shown.Alpha.Value is not null);
    }

    // The first occurrence of a message, read last, takes the place of the one measured before: the base stays, and every value that changes changes by that item. How many more are repeated does not say
    // how many took a place, and the measurement of before may not be the last one, when that counted the other way.
    [Theory]
    [InlineData(1, 0, 0, false)]
    [InlineData(1, Limit, 0, false)]
    [InlineData(Limit, 0, 0, false)]
    [InlineData(1, 0, Limit - 1, false)]
    [InlineData(1, 0, Limit, true)]
    [InlineData(0, 0, 0, true)]
    public void OccurrencesThatTakeThePlaceOfTheOnesMeasuredHideTheValuesOverTheBase(int exchanged, int repeated, int more, bool told)
    {
        ItemReading[] first =
        [
            .. Items(101, 20, "a", "a"), .. Items(121, 20, "b", "b"), .. Items(141, 20, "c", "c"),
            .. Items(201, Limit, "a", "b").Select(reading => reading with { FirstOccurrence = reading.Item - 200 }),
        ];
        ItemReading[] last =
        [
            .. first, .. Items(1, exchanged, "a", "c").Select(reading => reading with { FirstOccurrence = reading.Item }),
            .. Items(301, repeated, "a", "a").Select(reading => reading with { FirstOccurrence = 101 }), .. Items(401, more, "c", "c"),
        ];

        var shown = MeasurementDisclosure.Of([Measured(first), Every(first), Measured(last)], Limit)!;

        var whole = 60 + Limit + more;
        int? items = told ? whole : null;
        Assert.Equal((whole, whole), (shown.Total.Items, shown.Partial.Items));
        Assert.Equal((items, items), (shown.Alpha.Items, shown.Principal.Items));
        Assert.All([.. shown.WithoutAccepted, Assert.Single(shown.Pairs).Result], result => Assert.Equal(told, result.Items is not null));

        // The one that took a place moved a category by one, which hides another with it.
        Assert.Equal(exchanged is 0, shown.Categories[2].Result.Items is not null);
    }

    // No other item repeats what comes back to a person, so an occurrence that takes a place in the base takes none here; few more that came back hide it all the same.
    [Theory]
    [InlineData(0, 8)]
    [InlineData(1, null)]
    public void PersonAgainstThemselvesIsToldWhenAnOccurrenceTakesAPlaceInTheBase(int more, int? told)
    {
        static ItemReading[] Again(ItemReading[] readings, int count) => [.. readings.Where(reading => reading.Person == "P1").Take(count).Select(reading => reading with { SecondPass = true })];
        var returning = new Dictionary<string, int> { ["P1"] = 9 };
        ItemReading[] first = [.. Items(101, 40, "a", "a"), Readings.Of(201, "P1", "a") with { FirstOccurrence = 1 }, Readings.Of(201, "P2", "b") with { FirstOccurrence = 1 }];
        ItemReading[] last = [.. first, .. Items(1, 1, "a", "a").Select(reading => reading with { FirstOccurrence = 1 })];

        var shown = MeasurementDisclosure.Of([Measured([.. first, .. Again(first, 8)], [], returning), Measured([.. last, .. Again(first, 8 + more)], [], returning)], Limit)!;

        Assert.Equal((41, null, told), (shown.Total.Items, shown.Alpha.Items, Assert.Single(shown.Consistency).Result.Items));
    }

    // Counted the other way, the same readings exchange nothing: only what the base changed by is weighed.
    [Fact]
    public void OtherWayOfCountingTheRepeatedExchangesNoItem()
    {
        ItemReading[] readings = [.. Items(1, 40, "a", "a"), .. Repeated(41, 2), .. Alone(51, 10)];

        var shown = MeasurementDisclosure.Of([Every(readings), Measured(readings)], Limit)!;

        Assert.Equal((40, null, 10), (shown.Total.Items, shown.Alpha.Items, shown.SingleReading.Items));
    }

    // Of 24, 4 apart; of 26, 5: the two more are told, and nothing says of whom or of which category they are.
    [Fact]
    public void LastMeasurementAFewItemsAfterTellsTheBaseAndHidesWhatChangedLittle()
    {
        ItemReading[] first = [.. Items(1, 14, "a", "a"), .. Items(15, 6, "b", "b"), .. Items(21, 4, "a", "b")];
        ItemReading[] last = [.. first, .. Items(25, 1, "a", "a"), .. Items(26, 1, "a", "b")];

        var shown = MeasurementDisclosure.Of([Measured(first), Measured(last)], Limit)!;

        Assert.Equal((new ShownResult(Fraction.Of(21, 26), 26, Concealment.None), 26), (shown.Total, shown.Partial.Items));
        Assert.All(
            [shown.Alpha, shown.Principal, .. shown.WithoutAccepted, .. shown.Dimensions.Concat(shown.Categories).Concat(shown.Pairs).Concat(shown.Uses).Select(row => row.Result)],
            result => Assert.Null(result.Items));
        Assert.Empty(shown.Swaps);
        Assert.True(shown.HidesSwaps);
        Assert.NotEmpty(shown.Categories);
        Assert.NotEmpty(shown.Uses);
    }

    [Theory]
    [InlineData(50, Concealment.None)]
    [InlineData(51, Concealment.Together)]
    [InlineData(50 + Limit - 1, Concealment.Together)]
    [InlineData(50 - Limit + 1, Concealment.Together)]
    [InlineData(50 + Limit, Concealment.None)]
    [InlineData(50 - Limit, Concealment.None)]
    public void ItemsMeasuredAFewAwayFromWhatTheProgressToldHideTheMeasurement(int readTwice, Concealment why)
    {
        var measured = Measured(Items(1, 50, "a", "a"));

        Assert.Equal(why, MeasurementDisclosure.OfTheBase(measured, Limit, readTwice));
        Assert.Equal(why is Concealment.None ? 50 : null, MeasurementDisclosure.Of([measured], Limit, readTwice)?.Total.Items);
    }

    [Fact]
    public void AnyCountTheProgressToldBeforeIsWeighed()
    {
        var measured = Measured(Items(1, 50, "a", "a"));

        Assert.Null(MeasurementDisclosure.Of([measured], Limit, 48, 60));
        Assert.Equal(Concealment.Small, MeasurementDisclosure.OfTheBase(Measured(Items(1, Limit - 1, "a", "a")), Limit, Limit));
    }

    [Fact]
    public void CountThatChangedLittleSinceTheMeasurementBeforeIsHiddenWithWhatGivesItBack()
    {
        var before = Measured([.. Items(1, 20, "a", "a"), .. Items(21, 10, "b", "b"), .. Items(31, 40, "c", "c"), .. Alone(200, 12)]);
        var after = Measured([.. Items(1, 20, "a", "a"), .. Items(21, 12, "b", "b"), .. Items(41, 60, "c", "c"), .. Alone(200, 14)]);

        var shown = MeasurementDisclosure.Of([before, after], Limit)!;

        // "b" went from ten to twelve; with "a", that did not change, the two would still tell the difference of two, so "c" goes along.
        Assert.Equal([Together, Together, Together], shown.Categories.Select(row => row.Result));
        Assert.Equal(Together, shown.SingleReading);
        Assert.Equal(92, shown.Total.Items);
        Assert.Equal([20, 12, 60], MeasurementDisclosure.Of([after], Limit)!.Categories.Select(row => row.Result.Items));
    }

    [Theory]
    [InlineData(Limit - 1, null)]
    [InlineData(Limit, 10 + Limit)]
    [InlineData(0, 10)]
    public void ChangeIsWeighedByTheSameLimit(int change, int? told)
    {
        var before = Measured([.. Items(1, 50, "a", "a"), .. Alone(200, 10)]);
        var after = Measured([.. Items(1, 60, "a", "a"), .. Alone(200, 10 + change)]);

        Assert.Equal(told, MeasurementDisclosure.Of([before, after], Limit)!.SingleReading.Items);
    }

    [Fact]
    public void ChangeSinceAnyOfTheMeasurementsBeforeCounts()
    {
        int[] alones = [10, 20, 12];
        CampaignMeasurement[] series = [.. alones.Select((alone, index) => Measured([.. Items(1, 50 + (10 * index), "a", "a"), .. Alone(200, alone)]))];

        Assert.Equal(Together, MeasurementDisclosure.Of(series, Limit)!.SingleReading);
        Assert.Equal(12, MeasurementDisclosure.Of(series[1..], Limit)!.SingleReading.Items);
    }

    [Fact]
    public void DimensionTheMeasurementBeforeDidNotHaveIsTold()
    {
        var after = Measured([.. Items(1, 20, "a", "a").Select(reading => Toned(reading, true))]);
        var before = after with { All = after.All with { Dimensions = after.All.Dimensions with { Axes = [] } } };

        Assert.Equal(20, Assert.Single(MeasurementDisclosure.Of([before, after], Limit)!.Dimensions).Result.Items);
    }

    [Fact]
    public void MeasurementKeptBeforeTheDiagnosisTellsTheRest()
    {
        var shown = MeasurementDisclosure.Of([Measured(Items(1, 20, "a", "b")) with { Diagnosis = null }], Limit)!;

        Assert.Equal((20, 0, 0, 0), (shown.Total.Items, shown.Categories.Count, shown.Swaps.Count, shown.Uses.Count));
    }

    private static ShownMeasurement Shown(ItemReading[] readings, params string[] categories) => MeasurementDisclosure.Of([Measured(readings, categories)], Limit)!;

    private static CampaignMeasurement Measured(ItemReading[] readings, string[]? categories = null, Dictionary<string, int>? returning = null) =>
        CampaignMeasure.Of(
            readings,
            new CampaignConventions(ReplicatedCounting.Once, [new MeasuredAxis("tone", ["low", "high"])], SuggestionOffered: true)
            {
                Categories = categories ?? [],
                Returning = returning ?? [],
            });

    private static CampaignMeasurement Every(ItemReading[] readings) => CampaignMeasure.Of(readings, new CampaignConventions(ReplicatedCounting.Every, [], SuggestionOffered: true));

    private static ItemReading[] Items(int first, int count, string one, string other) =>
        [.. Enumerable.Range(first, count).SelectMany(item => new[] { Readings.Of(item, "P1", one), Readings.Of(item, "P2", other) })];

    private static ItemReading[] Alone(int first, int count) => [.. Enumerable.Range(first, count).Select(item => Readings.Of(item, "P1", "a"))];

    /// <summary>Items two people read alike.</summary>
    private static ItemReading[] Between(int first, int count, string one, string other) =>
        [.. Items(first, count, "a", "a").Select(reading => reading with { Person = reading.Person == "P1" ? one : other })];

    private static ItemReading[] Undecided(int first, int count) =>
        [.. Items(first, count, "a", "a").Select(reading => reading.Person == "P1" ? reading with { Categories = [], Principal = null } : reading)];

    private static ItemReading[] Repeated(int first, int count) => [.. Items(first, count, "a", "a").Select(reading => reading with { FirstOccurrence = 1 })];

    private static ItemReading Toned(ItemReading reading, bool valued) => valued ? reading with { Dimensions = new Dictionary<string, string> { ["tone"] = "low" } } : reading;
}
