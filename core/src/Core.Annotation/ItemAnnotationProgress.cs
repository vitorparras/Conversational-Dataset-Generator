namespace Core.Annotation;

/// <summary>
/// The decisions on an item and the ones still to come. Not being able to decide is a decision; a person counts once, whatever corrections they made, and a decision stays counted
/// after the assignment of who made it is removed.
/// </summary>
/// <param name="Made">How many people decided the item.</param>
/// <param name="Missing">How many people the item is assigned to did not decide it yet.</param>
public sealed record ItemAnnotationProgress(int Made, int Missing)
{
    /// <summary>The state the two counts give.</summary>
    public ItemAnnotationState State => (Made, Missing) switch
    {
        (0, _) => ItemAnnotationState.NotStarted,
        (_, 0) => ItemAnnotationState.Closed,
        _ => ItemAnnotationState.Partial,
    };
}
