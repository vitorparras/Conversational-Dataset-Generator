namespace Core.Agreement.Tests;

public sealed class FractionTests
{
    [Fact]
    public void EqualValuesAreTheSameFraction() => Assert.Equal(Fraction.Of(-1, 2), Fraction.Of(-3, 6));

    [Fact]
    public void SumIsExact() => Assert.Equal(Fraction.Of(1, 1), Fraction.Sum([Fraction.Of(1, 2), Fraction.Of(1, 3), Fraction.Of(1, 6)]));

    [Fact]
    public void QuotientIsExact() => Assert.Equal(Fraction.Of(2, 9), Fraction.Of(2, 3).DividedBy(3));

    [Theory]
    [InlineData(0)]
    [InlineData(-2)]
    public void DenominatorThatIsNotPositiveIsRefused(int denominator) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Fraction.Of(1, denominator));
}
