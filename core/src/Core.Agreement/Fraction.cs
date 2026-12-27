using System.Numerics;

namespace Core.Agreement;

/// <summary>An exact quotient in lowest terms, so that equal values are equal and no sum depends on its order.</summary>
public sealed record Fraction
{
    internal const int Places = 6;
    internal static readonly BigInteger Scale = BigInteger.Pow(10, Places);

    private Fraction(BigInteger numerator, BigInteger denominator)
    {
        Numerator = numerator;
        Denominator = denominator;
    }

    public BigInteger Numerator { get; }

    /// <summary>Always positive.</summary>
    public BigInteger Denominator { get; }

    public static Fraction Of(BigInteger numerator, BigInteger denominator)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(denominator, BigInteger.Zero);
        var divisor = BigInteger.GreatestCommonDivisor(numerator, denominator);
        return new Fraction(numerator / divisor, denominator / divisor);
    }

    /// <summary>The value with the decimal places every measure is told with; a half goes away from zero.</summary>
    public decimal Rounded() => (decimal)(((BigInteger.Abs(Numerator) * Scale * 2) + Denominator) / (Denominator * 2)) / (decimal)Scale * Numerator.Sign;

    public static Fraction Sum(IEnumerable<Fraction> terms) =>
        terms.Aggregate(Of(0, 1), (sum, term) => Of((sum.Numerator * term.Denominator) + (term.Numerator * sum.Denominator), sum.Denominator * term.Denominator));

    public Fraction Minus(Fraction other) => Of((Numerator * other.Denominator) - (other.Numerator * Denominator), Denominator * other.Denominator);

    public Fraction Times(BigInteger factor) => Of(Numerator * factor, Denominator);

    public Fraction DividedBy(BigInteger divisor) => Of(Numerator, Denominator * divisor);

    /// <summary>The quotient by a positive fraction.</summary>
    public Fraction DividedBy(Fraction divisor) => Of(Numerator * divisor.Denominator, Denominator * divisor.Numerator);
}
