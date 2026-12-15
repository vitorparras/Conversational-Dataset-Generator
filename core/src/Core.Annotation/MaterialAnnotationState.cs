namespace Core.Annotation;

/// <summary>How far the annotation of a material went, its items and the whole told apart; derived at each reading and never stored, for who curates and never for who annotates.</summary>
public enum MaterialAnnotationState
{
    /// <summary>Nobody decided any item nor the whole.</summary>
    NotStarted = 0,

    /// <summary>Something was decided and some item is not closed.</summary>
    Partial = 1,

    /// <summary>Every item is closed and nobody decided the whole: not concluded, and not a demand that someone decide it.</summary>
    WholeOpen = 2,

    /// <summary>Every item is closed, and the whole was decided when the material is annotated as a whole.</summary>
    Concluded = 3,
}
