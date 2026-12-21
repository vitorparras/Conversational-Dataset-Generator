namespace Core.Persistence.Content.Glossary;

/// <summary>The examples of a version of the taxonomy, as they are looked for in the material.</summary>
/// <param name="Version">The version, as its file declares it.</param>
/// <param name="Examples">Every example of every category, of what it includes and of what it excludes.</param>
public sealed record TaxonomyExamples(string Version, IReadOnlyList<CategoryExample> Examples);

/// <summary>An example of a category.</summary>
/// <param name="Category">The identifier of the category.</param>
/// <param name="Text">The example.</param>
public sealed record CategoryExample(string Category, string Text);
