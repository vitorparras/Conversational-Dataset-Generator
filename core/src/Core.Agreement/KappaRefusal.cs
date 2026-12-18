namespace Core.Agreement;

/// <summary>The condition of the coefficient that what was asked does not meet.</summary>
public enum KappaRefusal
{
    /// <summary>It is defined for two people; the alpha is the one for any number of them.</summary>
    NotTwoPeople,

    /// <summary>It is defined for one label per item, with no order between labels, which only the principal is; the alpha is the one for sets.</summary>
    NotThePrincipal,
}
