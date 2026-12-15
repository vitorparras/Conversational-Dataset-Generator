namespace Core.Annotation;

/// <summary>How far the annotation of an item went among the people it is assigned to; derived at each reading and never stored, for who curates and never for who annotates.</summary>
public enum ItemAnnotationState
{
    /// <summary>Nobody decided the item yet.</summary>
    NotStarted = 0,

    /// <summary>Someone decided and someone the item is assigned to did not.</summary>
    Partial = 1,

    /// <summary>Everyone the item is assigned to decided, and at least one person did.</summary>
    Closed = 2,
}
