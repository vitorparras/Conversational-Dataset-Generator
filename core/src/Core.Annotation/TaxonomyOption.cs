namespace Core.Annotation;

/// <summary>One option of a closed list of the taxonomy: a value of an axis, or a reason for not deciding.</summary>
/// <param name="Id">The stable identifier, which is what an annotation records.</param>
/// <param name="Label">The label the screen shows.</param>
public sealed record TaxonomyOption(string Id, string Label);
