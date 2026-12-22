namespace Core.Persistence.Content.Glossary;

/// <summary>An example of a category.</summary>
/// <param name="Category">The identifier of the category.</param>
/// <param name="Text">The example.</param>
public sealed record CategoryExample(string Category, string Text);
