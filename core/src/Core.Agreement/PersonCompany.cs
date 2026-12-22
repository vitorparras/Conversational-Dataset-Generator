namespace Core.Agreement;

/// <summary>The categories a person used, each with how often the others followed.</summary>
/// <param name="Person">The code of the person.</param>
/// <param name="Categories">One result for each category, in the order of the codes.</param>
public sealed record PersonCompany(string Person, IReadOnlyList<CategoryCompany> Categories);
