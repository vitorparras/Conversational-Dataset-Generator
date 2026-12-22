namespace Core.Agreement;

/// <summary>Where the divergence sits, over the same items the measures compare. It tells where to look and never why, nor whether the campaign is good.</summary>
/// <param name="Categories">Every category the taxonomy has or somebody used, in the order of the codes.</param>
/// <param name="Swaps">The principals exchanged, among the pairs of readings the principal is compared by; an item of two readings is in one at most, so there they add up to the items the principal differs in.</param>
/// <param name="People">What each person used, in the order of their codes.</param>
public sealed record Diagnosis(IReadOnlyList<CategoryCompany> Categories, IReadOnlyList<CategorySwap> Swaps, IReadOnlyList<PersonCompany> People);
