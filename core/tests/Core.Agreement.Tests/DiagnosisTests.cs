namespace Core.Agreement.Tests;

/// <summary>Where the divergence of a campaign sits, by category, by two categories and by person, over the base of the measures (docs/requisitos/012-divergencia-arbitrada.md).</summary>
public sealed class DiagnosisTests
{
    private static readonly ItemReading[] Campaign =
    [
        Readings.Of(1, "P1", "a"), Readings.Of(1, "P2", "a"),
        Readings.Of(2, "P1", "a"), Readings.Of(2, "P2", "b"),
        Readings.Of(3, "P1", "b", "a"), Readings.Of(3, "P2", "a"),
        Readings.Of(4, "P1", "b"), Readings.Of(4, "P2", "b"),
        Readings.Of(5, "P1", "c"),
        Readings.Of(6, "P1", "c"), Readings.Of(6, "P2", "c") with { Categories = [], Principal = null },
    ];

    [Fact]
    public void CompanyOfEachCategory()
    {
        var categories = Diagnose(Campaign).Categories;

        // Used in the items 1 (both), 2 (one) and 3 (both): four of the five readings with it were followed.
        Assert.Equal([("a", 3, 5, Fraction.Of(4, 5)), ("b", 3, 4, Fraction.Of(1, 2))], categories.Select(category => (category.Category, category.Items, category.Uses, category.Value!)));
    }

    [Fact]
    public void ReadingIsFollowedByThePartOfTheOthersWithTheCategory()
    {
        var category = Assert.Single(Diagnose(Readings.Of(1, "P1", "a"), Readings.Of(1, "P2", "a"), Readings.Of(1, "P3", "b")).Categories, one => one.Category == "a");

        Assert.Equal((1, 2, Fraction.Of(1, 2)), (category.Items, category.Uses, category.Value));
    }

    [Fact]
    public void SwapsBetweenPairsCloseWithTheMeasure()
    {
        var measured = Measure(Campaign);
        var principal = measured.All.Observed.Principal.Observed;

        var swaps = measured.Diagnosis!.Swaps;

        Assert.Equal([new CategorySwap("a", "b", 2)], swaps);
        Assert.Equal(principal.Credit, Fraction.Of(principal.Items - swaps.Sum(swap => swap.Items), 1));
    }

    [Fact]
    public void SwapWithAPrincipalOfATieIsLeftOutAsTheMeasureLeavesIt()
    {
        var measured = Measure(Readings.Of(1, "P1", "a"), Readings.Of(1, "P2", "b") with { PrincipalDerived = true });

        Assert.Empty(measured.Diagnosis!.Swaps);
        Assert.Equal(1, measured.All.Observed.Principal.ChosenAgainstTied);
    }

    [Fact]
    public void ItemOfThreeReadingsCountsOnceInEachSwapItHas() =>
        Assert.Equal(
            [new CategorySwap("a", "b", 1), new CategorySwap("a", "c", 1), new CategorySwap("b", "c", 1)],
            Diagnose(Readings.Of(1, "P1", "c"), Readings.Of(1, "P2", "a"), Readings.Of(1, "P3", "b")).Swaps);

    [Fact]
    public void SwapTwoPairsOfTheSameItemMakeCountsOnce() =>
        Assert.Equal([new CategorySwap("a", "b", 1)], Diagnose(Readings.Of(1, "P1", "a"), Readings.Of(1, "P2", "a"), Readings.Of(1, "P3", "b")).Swaps);

    [Fact]
    public void EachPersonIsToldByCodeWithTheirOwnCompany()
    {
        var people = Diagnose(Campaign).People;

        Assert.Equal(["P1", "P2"], people.Select(person => person.Person));
        Assert.Equal([("a", 3, Fraction.Of(2, 3)), ("b", 2, Fraction.Of(1, 2))], people[0].Categories.Select(use => (use.Category, use.Items, use.Value!)));
        Assert.Equal([("a", 2, Fraction.Of(1, 1)), ("b", 2, Fraction.Of(1, 2))], people[1].Categories.Select(use => (use.Category, use.Items, use.Value!)));
    }

    [Fact]
    public void CategoryNobodyUsedInAnItemComparedIsToldWithNone()
    {
        var categories = Diagnose(Campaign, "a", "b", "c", "d").Categories;

        Assert.Equal([("a", 3), ("b", 3), ("c", 0), ("d", 0)], categories.Select(category => (category.Category, category.Items)));
        Assert.Null(categories[^1].Value);
    }

    private static Diagnosis Diagnose(params ItemReading[] readings) => Measure(readings).Diagnosis!;

    private static Diagnosis Diagnose(ItemReading[] readings, params string[] categories) => Measure(readings, categories).Diagnosis!;

    private static CampaignMeasurement Measure(params ItemReading[] readings) => Measure(readings, []);

    private static CampaignMeasurement Measure(ItemReading[] readings, string[] categories) =>
        CampaignMeasure.Of(readings, new CampaignConventions(ReplicatedCounting.Once, [], SuggestionOffered: false) { Categories = categories });
}
