namespace Core.Agreement;

/// <summary>The principal categories a person used, in the order of their codes.</summary>
public sealed record PersonUse(string Person, IReadOnlyList<CategoryUse> Categories);
