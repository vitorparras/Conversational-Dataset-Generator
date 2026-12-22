namespace Core.Persistence.Content.Glossary;

/// <summary>What the search for the examples of a taxonomy in the material found.</summary>
/// <param name="Categories">The categories with an example that occurs in the material.</param>
/// <param name="Unopened">How many items could not be opened to say.</param>
public sealed record CategoriesFound(IReadOnlyList<string> Categories, int Unopened);
