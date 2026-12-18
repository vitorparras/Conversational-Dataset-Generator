namespace Core.Agreement.Tests;

public sealed class FractionTests
{
    [Fact]
    public void EqualValuesAreTheSameFraction() => Assert.Equal(Fraction.Of(-1, 2), Fraction.Of(-3, 6));

    [Fact]
    public void SumIsExact() => Assert.Equal(Fraction.Of(1, 1), Fraction.Sum([Fraction.Of(1, 2), Fraction.Of(1, 3), Fraction.Of(1, 6)]));

    [Fact]
    public void QuotientIsExact() => Assert.Equal(Fraction.Of(2, 9), Fraction.Of(2, 3).DividedBy(3));

    [Fact]
    public void ProductIsExact() => Assert.Equal(Fraction.Of(3, 2), Fraction.Of(1, 4).Times(6));

    [Fact]
    public void DifferenceIsExact() => Assert.Equal(Fraction.Of(-1, 6), Fraction.Of(1, 3).Minus(Fraction.Of(1, 2)));

    [Fact]
    public void QuotientByAFractionIsExact() => Assert.Equal(Fraction.Of(-3, 4), Fraction.Of(-1, 2).DividedBy(Fraction.Of(2, 3)));

    [Theory]
    [InlineData(0)]
    [InlineData(-2)]
    public void DenominatorThatIsNotPositiveIsRefused(int denominator) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Fraction.Of(1, denominator));
}
