using Core.Ingestion.Measuring;
using Core.Persistence.Content.Measuring;

namespace Core.Host.Campaigning;

/// <summary>
/// What the progress tells of the items read more than once. They sit beside every count of items measured the agreement screen may show: closer than the limit, subtracting the two would give back
/// the few between (0088).
/// </summary>
internal static class ReadTwiceCut
{
    /// <summary>The items read more than once and the rest of the campaign, as the progress shows them.</summary>
    internal static SlicedCounts Of(long twice, long items, IReadOnlyList<long> measured, int limit) =>
        measured.All(count => SmallSliceRule.ShowsBeside(twice, count, limit)) ? SmallSliceRule.WithTotalKnown([twice, items - twice], limit) : new SlicedCounts([null, null], null);

    /// <inheritdoc cref="ReadTwiceTelling" />
    internal static long? Told(long twice, long items, IReadOnlyList<long> measured, int limit) => Of(twice, items, measured, limit).Parts[0];
}
