namespace Core.Annotation.Suggesting;

/// <summary>What a mechanism suggests for an item: the categories and the principal among them. It is shown, never marked.</summary>
/// <param name="Categories">The categories suggested, in the order of the version.</param>
/// <param name="Principal">The principal suggested, one of the categories.</param>
public sealed record Suggestion(IReadOnlyList<string> Categories, string Principal);
