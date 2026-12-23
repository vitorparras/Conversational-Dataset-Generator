namespace Core.Ingestion.Contracts.Measuring;

/// <summary>
/// The parts the campaign publishes in the progress (0088), in order: the items decided, the ones waiting another reading, the rest, the ones read twice, the rest, and the items. Each count goes
/// with what the total leaves of it, and the total is a part too, so that no count shown, the total among them, moves by less than the limit between two readings.
/// </summary>
public static class CampaignParts
{
    /// <summary>The parts of the campaign, from the counts of the reading.</summary>
    /// <param name="decided">The items decided.</param>
    /// <param name="waiting">The items read by some and waiting another reading.</param>
    /// <param name="twice">The items read by more than one person.</param>
    /// <param name="items">The items of the campaign, the emptied left out.</param>
    public static long[] Of(long decided, long waiting, long twice, long items) => [decided, waiting, items - decided - waiting, twice, items - twice, items];

    /// <summary>The campaign the parts are of.</summary>
    /// <param name="parts">The parts, in the order of <see cref="Of"/>.</param>
    public static ToldCampaign Read(IReadOnlyList<long> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        return new ToldCampaign(parts[0], parts[1], parts[3], parts[5]);
    }
}
