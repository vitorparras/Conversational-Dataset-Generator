namespace Core.Annotation;

/// <summary>One category of a taxonomy: a subcategory is a category with a parent, and marking it does not mark the parent.</summary>
/// <param name="Id">The stable identifier, which is what an annotation records.</param>
/// <param name="Label">The label the screen shows.</param>
/// <param name="Definition">The definition the person decides by.</param>
/// <param name="Includes">Examples of what the category includes, never a passage of real material.</param>
/// <param name="Excludes">Examples of what it does not include.</param>
/// <param name="Key">The key that marks it on the screen: one character.</param>
/// <param name="Parent">The identifier of the parent category, declared before it in the file; null when it has none.</param>
public sealed record TaxonomyCategory(
    string Id, string Label, string Definition, IReadOnlyList<string> Includes, IReadOnlyList<string> Excludes, string Key, string? Parent = null);
