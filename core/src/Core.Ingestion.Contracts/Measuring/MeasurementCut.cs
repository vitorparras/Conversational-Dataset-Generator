namespace Core.Ingestion.Contracts.Measuring;

/// <summary>
/// What a measurement still tells beside what the other screens had told when it was made: the screen that publishes last hides its number, and the items measured, which every result is over, are the
/// last to hide.
/// </summary>
public static class MeasurementCut
{
    /// <summary>The counts told: all of them, or without the ones of one reading, or without the undecided and the repeated, or without the three; none when even so a small group is given back.</summary>
    /// <param name="measurement">The measurement, with the counts it tells by itself.</param>
    /// <param name="others">What the other screens had told.</param>
    /// <param name="groups">The small groups of the campaign.</param>
    public static MeasuredCounts? Of(CampaignScreen measurement, IReadOnlyList<CampaignScreen> others, SmallGroups groups)
    {
        ArgumentNullException.ThrowIfNull(measurement);
        ArgumentNullException.ThrowIfNull(measurement.Measured);
        ArgumentNullException.ThrowIfNull(others);
        ArgumentNullException.ThrowIfNull(groups);
        var whole = measurement.Measured;
        var withoutLeftOut = whole with { Undecided = null, Replicated = null };
        MeasuredCounts[] choices = [whole, whole with { SingleReading = null }, withoutLeftOut, withoutLeftOut with { SingleReading = null }];
        return choices.FirstOrDefault(told => !groups.GivenBackBy([.. others, measurement with { Measured = told }]));
    }
}
