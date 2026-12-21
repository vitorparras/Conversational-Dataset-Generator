namespace Core.Persistence.Content;

/// <summary>What became of an annotation.</summary>
public enum AnnotationOutcome
{
    /// <summary>Written with its event.</summary>
    Recorded = 0,

    /// <summary>The item or the conversation does not exist in the domain of the session.</summary>
    ItemNotFound = 1,

    /// <summary>The annotation to correct does not exist in the domain, or is of another person or of another target.</summary>
    CorrectedNotFound = 2,

    /// <summary>The annotation to correct was already corrected; a correction corrects the last.</summary>
    AlreadyCorrected = 3,

    /// <summary>The chain did not record the event, so nothing was written.</summary>
    NotRecorded = 4,

    /// <summary>The text of the item changed after the limits of the span were measured, so nothing was written.</summary>
    TextChanged = 5,

    /// <summary>No campaign is open in the domain on the version of the taxonomy the annotation was made under, so nothing was written.</summary>
    NoOpenCampaign = 6,

    /// <summary>The item is a labelled sequence, which is annotated on a span of it, so nothing was written.</summary>
    SpanRequired = 7,

    /// <summary>The form was opened in another campaign than the one open, so nothing was written.</summary>
    OtherCampaign = 8,
}
