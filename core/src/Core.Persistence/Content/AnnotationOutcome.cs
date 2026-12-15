namespace Core.Persistence.Content;

/// <summary>What became of an annotation.</summary>
public enum AnnotationOutcome
{
    /// <summary>Written with its event.</summary>
    Recorded = 0,

    /// <summary>The item does not exist in the domain of the session.</summary>
    ItemNotFound = 1,

    /// <summary>The annotation to correct does not exist in the domain, or is of another person or of another item.</summary>
    CorrectedNotFound = 2,

    /// <summary>The annotation to correct was already corrected; a correction corrects the last.</summary>
    AlreadyCorrected = 3,

    /// <summary>The chain did not record the event, so nothing was written.</summary>
    NotRecorded = 4,
}
