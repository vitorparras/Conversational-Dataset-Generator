namespace Core.Agreement;

/// <summary>One less the disagreement observed over the one chance would give, with the distance it was computed by.</summary>
/// <param name="Convention">What was compared; the distance is one less the credit of its function.</param>
/// <param name="ObservedDisagreement">The disagreement within the items; none when there was nothing to compare.</param>
/// <param name="ChanceDisagreement">The disagreement among all the readings that entered, whatever their item; none when there was nothing to compare.</param>
public sealed record AlphaCoefficient(AgreementConvention Convention, Fraction? ObservedDisagreement, Fraction? ChanceDisagreement)
{
    /// <summary>The coefficient, up to one; none when there was nothing to compare or when every reading gave the same set.</summary>
    public Fraction? Value => ObservedDisagreement is { } observed && ChanceDisagreement is { } chance ? PairCredit.Corrected(observed, chance) : null;
}
