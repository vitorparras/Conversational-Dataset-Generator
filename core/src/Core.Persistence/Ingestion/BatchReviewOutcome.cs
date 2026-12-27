namespace Core.Persistence.Ingestion;

/// <summary>What became of a request about the review of a batch.</summary>
public enum BatchReviewOutcome
{
    /// <summary>The sample was drawn and written, and the draw is in the chain.</summary>
    Drawn,

    /// <summary>The review found nothing and is in the chain: the batch can be accepted.</summary>
    Reviewed,

    /// <summary>The review found personal data not treated: the whole batch was rejected, its material removed, and the review stays in the chain.</summary>
    Rejected,

    /// <summary>The event could not be recorded, and nothing changed; the refusal says why.</summary>
    NotRecorded,

    /// <summary>The domain has no such batch.</summary>
    NotFound,

    /// <summary>The batch is not open: a closed batch is neither sampled nor reviewed.</summary>
    NotOpen,

    /// <summary>The sample of the batch was drawn before, and it is drawn once.</summary>
    AlreadySampled,

    /// <summary>The sample of the batch was not drawn yet, and a review is of a sample.</summary>
    NotSampled,

    /// <summary>The sample was reviewed before, and it is reviewed once.</summary>
    AlreadyReviewed,

    /// <summary>The finding is not a name of lowercase letters, digits and underscores.</summary>
    FindingRefused,

    /// <summary>The installation declares no size for the sample, and nothing is drawn without it.</summary>
    SizeNotDeclared,

    /// <summary>The place of the sample was marked as reviewed.</summary>
    Marked,

    /// <summary>The place was marked before, and a place is marked once.</summary>
    AlreadyMarked,

    /// <summary>The place is not the one right after the last marked: the review goes from the first item of the sample to the last, one by one.</summary>
    PlaceNotNext,

    /// <summary>The review found nothing, the batch was accepted with it, and both are in the chain.</summary>
    Approved,

    /// <summary>The material of the batch is already in an accepted batch of the domain: this one was not accepted.</summary>
    AlreadyReceived,

    /// <summary>Some places of the sample were not marked yet, and a batch is approved only after the review of the whole sample.</summary>
    ReviewIncomplete,

    /// <summary>An item of the sample has no pseudonymized text: it is not marked as reviewed, and the batch is not approved with it.</summary>
    NotPseudonymized,

    /// <summary>The place is not the first item of the sample without the pseudonymized text, or the review has not reached it: the review is not refused there, and nothing is written.</summary>
    SamplePseudonymized,

    /// <summary>An item of the sample up to the place is not cleared for the version it holds: the review neither reads it nor passes it, and nothing is written.</summary>
    Withheld,

    /// <summary>The place is not the first withheld item of the sample, or the review has not reached it: the review is not refused there as withheld, and nothing is written.</summary>
    NotWithheld,

    /// <summary>The submission that opened the batch has not ended: no sample is drawn and the batch is not approved, and nothing is written.</summary>
    Unfinished,
}

