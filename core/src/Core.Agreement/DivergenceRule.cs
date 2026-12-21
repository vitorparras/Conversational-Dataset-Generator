namespace Core.Agreement;

/// <summary>Where two independent readings of one item differ, in what the campaign declared that counts, and nowhere else.</summary>
public static class DivergenceRule
{
    /// <summary>One decided and the other did not.</summary>
    public const string Outcome = "outcome";

    /// <summary>The sets of categories are not the same.</summary>
    public const string Categories = "categories";

    /// <summary>The principal categories are not the same.</summary>
    public const string Principal = "principal";

    /// <summary>What comes before the code of a dimension whose values are not the same.</summary>
    public const string AxisPrefix = "axis/";

    /// <summary>What the two readings differ in, among what counts; none when there is no divergence.</summary>
    /// <param name="first">One reading; it is undecided when it has no category.</param>
    /// <param name="second">The other reading.</param>
    /// <param name="categories">Whether the set of categories counts.</param>
    /// <param name="principal">Whether the principal category counts.</param>
    /// <param name="dimensions">Whether each dimension counts.</param>
    public static IReadOnlyList<string> Of(ItemReading first, ItemReading second, bool categories, bool principal, bool dimensions)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        if (first.Categories.Count == 0 || second.Categories.Count == 0)
        {
            return first.Categories.Count != second.Categories.Count ? [Outcome] : [];
        }

        var sameSet = first.Categories.ToHashSet(StringComparer.Ordinal).SetEquals(second.Categories);
        List<string> differs = [];
        if (categories && !sameSet)
        {
            differs.Add(Categories);
        }

        if (principal && first.Principal != second.Principal && !(sameSet && first.PrincipalDerived != second.PrincipalDerived))
        {
            differs.Add(Principal);
        }

        if (dimensions)
        {
            differs.AddRange(first.Dimensions.Keys.Union(second.Dimensions.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal)
                .Where(axis => first.Dimensions.GetValueOrDefault(axis) != second.Dimensions.GetValueOrDefault(axis))
                .Select(axis => AxisPrefix + axis));
        }

        return differs;
    }
}
