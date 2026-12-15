namespace Core.Annotation;

/// <summary>Where a label came from, derived by the core and never declared by who annotates.</summary>
public enum Provenance
{
    /// <summary>Created by the person: nothing was suggested, or nothing of it was kept.</summary>
    Created = 0,

    /// <summary>The suggestion, taken without change.</summary>
    Accepted = 1,

    /// <summary>The suggestion, with a part kept and a part changed.</summary>
    Corrected = 2,
}
