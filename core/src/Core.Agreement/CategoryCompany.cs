namespace Core.Agreement;

/// <summary>How often who used a category was followed by the other people who read the same item.</summary>
/// <param name="Category">The code of the category.</param>
/// <param name="Items">The items where somebody used it, among the ones measured.</param>
/// <param name="Uses">The readings with it.</param>
/// <param name="Followed">For each of those readings, the part of the other readings of the item that has the category too, added up.</param>
public sealed record CategoryCompany(string Category, int Items, int Uses, Fraction Followed)
{
    /// <summary>The proportion, from zero to one; none when nobody used the category.</summary>
    public Fraction? Value => Uses == 0 ? null : Followed.DividedBy(Uses);
}
