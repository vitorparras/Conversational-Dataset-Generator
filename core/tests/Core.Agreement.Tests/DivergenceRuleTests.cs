namespace Core.Agreement.Tests;

/// <summary>What opens a divergence between two readings of one item: only what the campaign declared, never a principal chosen against one of a tie, and never two undecided.</summary>
public sealed class DivergenceRuleTests
{
    private static readonly ItemReading Undecided = new(1, "zqx-b", [], null, PrincipalDerived: false, FirstOccurrence: null);

    [Fact]
    public void DifferenceInWhatWasNotDeclaredOpensNothing()
    {
        var first = Readings.Of(1, "zqx-a", "zqx-x", "zqx-y") with { Dimensions = Axis("zqx-baixo") };
        var second = Readings.Of(1, "zqx-b", "zqx-z") with { Dimensions = Axis("zqx-alto") };

        Assert.Empty(DivergenceRule.Of(first, second, categories: false, principal: false, dimensions: false));
        Assert.Equal(["categories"], DivergenceRule.Of(first, second, categories: true, principal: false, dimensions: false));
        Assert.Equal(["principal"], DivergenceRule.Of(first, second, categories: false, principal: true, dimensions: false));
        Assert.Equal(["axis/zqx-eixo"], DivergenceRule.Of(first, second, categories: false, principal: false, dimensions: true));
    }

    [Fact]
    public void EverythingDeclaredThatDiffersIsNamed()
    {
        var first = Readings.Of(1, "zqx-a", "zqx-x") with { Dimensions = Axis("zqx-baixo") };
        var second = Readings.Of(1, "zqx-b", "zqx-z") with { Dimensions = Axis("zqx-alto") };

        Assert.Equal(["categories", "principal", "axis/zqx-eixo"], DivergenceRule.Of(first, second, categories: true, principal: true, dimensions: true));
    }

    [Fact]
    public void DimensionsThatDifferAreNamedByTheirCode()
    {
        var first = Readings.Of(1, "zqx-a", "zqx-x") with { Dimensions = new Dictionary<string, string> { ["zqx-m"] = "zqx-baixo", ["zqx-n"] = "zqx-baixo" } };
        var second = Readings.Of(1, "zqx-b", "zqx-x") with { Dimensions = new Dictionary<string, string> { ["zqx-n"] = "zqx-alto", ["zqx-c"] = "zqx-alto" } };

        Assert.Equal(["axis/zqx-c", "axis/zqx-m", "axis/zqx-n"], DivergenceRule.Of(first, second, categories: true, principal: true, dimensions: true));
    }

    [Fact]
    public void ReadingNotGivenIsRefused()
    {
        var reading = Readings.Of(1, "zqx-a", "zqx-x");

        Assert.Throws<ArgumentNullException>("first", () => DivergenceRule.Of(null!, reading, categories: true, principal: true, dimensions: true));
        Assert.Throws<ArgumentNullException>("second", () => DivergenceRule.Of(reading, null!, categories: true, principal: true, dimensions: true));
    }

    [Fact]
    public void SameReadingInAnotherOrderOpensNothing()
    {
        var first = Readings.Of(1, "zqx-a", "zqx-x", "zqx-y") with { Dimensions = Axis("zqx-baixo") };
        var second = first with { Person = "zqx-b", Categories = ["zqx-y", "zqx-x"] };

        Assert.Empty(DivergenceRule.Of(first, second, categories: true, principal: true, dimensions: true));
    }

    [Fact]
    public void ChosenAgainstTieWithTheSameSetIsNoDivergence()
    {
        var chosen = Readings.Of(1, "zqx-a", "zqx-x", "zqx-y");
        var tie = Readings.Of(1, "zqx-b", "zqx-y", "zqx-x") with { PrincipalDerived = true };

        Assert.Empty(DivergenceRule.Of(chosen, tie, categories: true, principal: true, dimensions: true));
        Assert.Empty(DivergenceRule.Of(tie, chosen, categories: true, principal: true, dimensions: true));
    }

    [Fact]
    public void ChosenAgainstTieWithAnotherSetIsADivergence()
    {
        var chosen = Readings.Of(1, "zqx-a", "zqx-x", "zqx-y");
        var tie = Readings.Of(1, "zqx-b", "zqx-y", "zqx-z") with { PrincipalDerived = true };

        Assert.Equal(["principal"], DivergenceRule.Of(chosen, tie, categories: false, principal: true, dimensions: false));
    }

    [Fact]
    public void TwoPrincipalsChosenDifferentlyAreADivergence() =>
        Assert.Equal(
            ["principal"],
            DivergenceRule.Of(Readings.Of(1, "zqx-a", "zqx-x", "zqx-y"), Readings.Of(1, "zqx-b", "zqx-y", "zqx-x"), categories: true, principal: true, dimensions: true));

    [Fact]
    public void ValueAgainstNoneAlongADimensionIsADivergence()
    {
        var first = Readings.Of(1, "zqx-a", "zqx-x") with { Dimensions = Axis("zqx-baixo") };

        Assert.Equal(["axis/zqx-eixo"], DivergenceRule.Of(Readings.Of(1, "zqx-b", "zqx-x"), first, categories: true, principal: true, dimensions: true));
    }

    [Fact]
    public void OneUndecidedIsADivergence()
    {
        var decided = Readings.Of(1, "zqx-a", "zqx-x");

        Assert.Equal(["outcome"], DivergenceRule.Of(decided, Undecided, categories: true, principal: true, dimensions: true));
        Assert.Equal(["outcome"], DivergenceRule.Of(Undecided, decided, categories: false, principal: false, dimensions: false));
    }

    [Fact]
    public void TwoUndecidedAreNot() =>
        Assert.Empty(DivergenceRule.Of(Undecided, Undecided with { Person = "zqx-a" }, categories: true, principal: true, dimensions: true));

    private static Dictionary<string, string> Axis(string value) => new(StringComparer.Ordinal) { ["zqx-eixo"] = value };
}
