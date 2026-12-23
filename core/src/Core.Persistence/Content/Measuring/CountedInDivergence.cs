namespace Core.Persistence.Content.Measuring;

/// <summary>What the campaign declared that counts when two readings are compared.</summary>
/// <param name="Categories">Whether the set of categories counts.</param>
/// <param name="Principal">Whether the principal category counts.</param>
/// <param name="Axes">Whether each dimension counts.</param>
public sealed record CountedInDivergence(bool Categories, bool Principal, bool Axes);
