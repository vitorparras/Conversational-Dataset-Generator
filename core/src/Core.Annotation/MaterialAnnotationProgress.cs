namespace Core.Annotation;

/// <summary>
/// The decisions on a material, the ones of its items and the ones of the whole counted apart (requirement 026), so that every item decided never passes for the material decided.
/// </summary>
/// <param name="Items">How many items the material has to annotate.</param>
/// <param name="ItemsClosed">How many of them everyone they are assigned to decided.</param>
/// <param name="ItemDecisions">How many decisions were made on the items, each person counted once for each item.</param>
/// <param name="WholeDecisions">How many people decided the whole; none when the material is not annotated as a whole.</param>
public sealed record MaterialAnnotationProgress(int Items, int ItemsClosed, int ItemDecisions, int? WholeDecisions)
{
    /// <summary>The state the counts give.</summary>
    public MaterialAnnotationState State => (ItemDecisions, WholeDecisions) switch
    {
        (0, null or 0) => MaterialAnnotationState.NotStarted,
        _ when ItemsClosed < Items => MaterialAnnotationState.Partial,
        (_, 0) => MaterialAnnotationState.WholeOpen,
        _ => MaterialAnnotationState.Concluded,
    };
}
