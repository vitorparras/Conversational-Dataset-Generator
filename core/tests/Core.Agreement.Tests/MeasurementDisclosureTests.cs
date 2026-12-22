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
    }

    [Fact]
    public void SmallSwapTakesTheNextAlongAndTheMostFrequentComesFirst()
    {
        var shown = Shown([.. Items(1, 6, "a", "b"), .. Items(7, 30, "a", "c"), .. Items(37, 2, "b", "c"), .. Items(39, 20, "b", "d")]);

        Assert.Equal([("a", "c", 30), ("b", "d", 20), ("a", "b", null), ("b", "c", null)], shown.Swaps.Select(row => (row.Codes[0], row.Codes[1], row.Result.Items)));
        Assert.Equal([Together, Together], shown.Swaps.Skip(2).Select(row => row.Result));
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

    [Fact]
    public void FewLeftOutAreHiddenEachByItself()
    {
        ItemReading[] undecided = [.. Items(31, 6, "a", "a").Select(reading => reading.Person == "P1" ? reading with { Categories = [], Principal = null } : reading)];
        ItemReading[] repeated = [.. Items(41, 3, "a", "a").Select(reading => reading with { FirstOccurrence = 1 })];

        var shown = Shown([.. Items(1, 20, "a", "a"), .. Items(21, 2, "a", "a").Where(reading => reading.Person == "P1"), .. undecided, .. repeated]);

        Assert.Equal((Small, 6, Small), (shown.SingleReading, shown.Undecided.Items, shown.Replicated));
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

        Assert.Equal((52, 52, 52), (shown.Total.Items, shown.Partial.Items, shown.Alpha.Items));
        Assert.Equal(Together, shown.Principal);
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
        CampaignMeasurement[] series = [.. new[] { 10, 20, 12 }.Select((alone, index) => Measured([.. Items(1, 50 + (10 * index), "a", "a"), .. Alone(200, alone)]))];

        Assert.Equal(Together, MeasurementDisclosure.Of(series, Limit)!.SingleReading);
        Assert.Equal(12, MeasurementDisclosure.Of(series[1..], Limit)!.SingleReading.Items);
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

    private static ItemReading[] Items(int first, int count, string one, string other) =>
        [.. Enumerable.Range(first, count).SelectMany(item => new[] { Readings.Of(item, "P1", one), Readings.Of(item, "P2", other) })];

    private static ItemReading[] Alone(int first, int count) => [.. Enumerable.Range(first, count).Select(item => Readings.Of(item, "P1", "a"))];

    private static ItemReading Toned(ItemReading reading, bool valued) => valued ? reading with { Dimensions = new Dictionary<string, string> { ["tone"] = "low" } } : reading;
}
