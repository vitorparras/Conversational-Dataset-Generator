namespace Core.Agreement;

/// <summary>How much the readings coincide, with no discount for chance.</summary>
/// <param name="Convention">What was compared and how it was credited.</param>
/// <param name="Credit">The numerator: the credits of the items added up.</param>
/// <param name="Items">The denominator: the items compared.</param>
public sealed record ObservedAgreement(AgreementConvention Convention, Fraction Credit, int Items)
{
    /// <summary>The exact proportion, from zero to one; none when there was nothing to compare.</summary>
    public Fraction? Value => Items == 0 ? null : Credit.DividedBy(Items);
}
