namespace Core.Annotation;

/// <summary>
/// Which material is annotated as a whole, besides item by item (requirement 026): the conversation, and the document in more than one part, since the one in a single
/// part is that part. The comment stands alone, and the labeled sequence is annotated by span.
/// </summary>
public static class WholeMaterialRule
{
    /// <summary>Whether the material is annotated as a whole.</summary>
    /// <param name="form">The form of the material, by the name the ingestion gives it; none when none was declared.</param>
    /// <param name="parts">How many items the material has.</param>
    public static bool Admits(string? form, int parts) => form switch
    {
        "conversation" => true,
        "document" => parts > 1,
        _ => false,
    };
}
