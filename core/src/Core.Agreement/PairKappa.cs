using System.Numerics;

namespace Core.Agreement;

/// <summary>The agreement of two people on the principal, discounted of chance, with what the coefficient alone would hide.</summary>
/// <param name="Base">The items of the campaign the pair was taken from.</param>
/// <param name="First">What the first person used, over the items compared.</param>
/// <param name="Second">What the second person used, over the items compared.</param>
/// <param name="Observed">The agreement of the pair with no discount, and the items compared.</param>
/// <param name="ChosenAgainstTied">The items both read and left out, for having a chosen principal against a derived one.</param>
public sealed record PairKappa(AgreementBase Base, PersonUse First, PersonUse Second, ObservedAgreement Observed, int ChosenAgainstTied)
{
    /// <summary>The agreement expected if each person gave the categories at random, as often as they used them; none when there was nothing to compare.</summary>
    public Fraction? Chance => Observed.Items == 0
        ? null
        : Fraction.Of(
            First.Categories.Join(Second.Categories, use => use.Category, use => use.Category, (first, second) => (BigInteger)first.Items * second.Items)
                .Aggregate(BigInteger.Zero, BigInteger.Add),
            (BigInteger)Observed.Items * Observed.Items);

    /// <summary>The part of the readings of both that fell on the category they used most: the higher it is, the more the chance term lowers the coefficient.</summary>
    public Fraction? Concentration => Observed.Items == 0
        ? null
        : Fraction.Of(First.Categories.Concat(Second.Categories).GroupBy(use => use.Category).Max(uses => uses.Sum(use => use.Items)), 2 * (BigInteger)Observed.Items);

    /// <summary>The coefficient, up to one; none when there was nothing to compare or when chance alone gives full agreement.</summary>
    public Fraction? Value => Observed.Value is { } observed && Chance is { } chance
        ? PairCredit.Corrected(PairCredit.Full.Minus(observed), PairCredit.Full.Minus(chance))
        : null;

    public KappaCaution? Caution => Value is { Numerator.Sign: < 0 } ? KappaCaution.InstructionOrLabelsAtFault : null;
}
