namespace Core.Persistence.Content.Measuring;

/// <summary>What became of the request of a measurement; nothing is written but when it was kept.</summary>
public enum MeasurementOutcome
{
    /// <summary>It was measured and kept, with its event.</summary>
    Kept,

    /// <summary>The person does not evaluate the domain by a grant in force.</summary>
    NotEvaluation,

    /// <summary>The domain has no such campaign.</summary>
    NotFound,

    /// <summary>More than one campaign was asked for together, and their numbers do not add up.</summary>
    SeveralCampaigns,

    /// <summary>The last measurement is already of these readings, or the campaign is open and the base changed by less than the limit since it, and the two together would tell who changed it.</summary>
    TooCloseToTheLast,

    /// <summary>The chain did not take the event.</summary>
    NotRecorded,
}
