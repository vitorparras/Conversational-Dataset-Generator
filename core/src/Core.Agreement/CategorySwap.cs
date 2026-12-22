namespace Core.Agreement;

/// <summary>Two categories given as principal to the same item by different people, in the order of their codes.</summary>
/// <param name="First">The code of one.</param>
/// <param name="Second">The code of the other.</param>
/// <param name="Items">The items where it happened.</param>
public sealed record CategorySwap(string First, string Second, int Items);
