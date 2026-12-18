namespace Core.Agreement;

/// <summary>What is compared between two readings of an item.</summary>
public enum AgreementKind
{
    /// <summary>The set of categories, and only an identical set agrees.</summary>
    SetTotal,

    /// <summary>The set of categories, and an overlap earns part of the credit.</summary>
    SetPartial,

    /// <summary>The principal category.</summary>
    Principal,

    /// <summary>The value along one dimension.</summary>
    Dimension,

    /// <summary>The limits of the stretch marked.</summary>
    Boundary,
}
