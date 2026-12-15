namespace Core.Annotation;

/// <summary>
/// Which material is annotated as a whole, besides item by item (requirement 026): the conversation and the document, when they have more than one part. The comment stands alone, and
/// the labeled sequence is annotated by span.
/// </summary>
public static class WholeMaterialRule
{
    /// <summary>The forms annotated as a whole, by the names the ingestion gives them.</summary>
    public static IReadOnlyList<string> Forms { get; } = ["conversation", "document"];

    /// <summary>Whether the material is annotated as a whole.</summary>
    /// <param name="form">The form of the material; none when none was declared.</param>
    /// <param name="parts">How many items the material has.</param>
    public static bool Admits(string? form, int parts) => parts > 1 && Forms.Contains(form, StringComparer.Ordinal);
}
