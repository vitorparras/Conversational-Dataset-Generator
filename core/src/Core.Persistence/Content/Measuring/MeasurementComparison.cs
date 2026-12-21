namespace Core.Persistence.Content.Measuring;

/// <summary>Says whether two measurements can be compared, and by which points they cannot.</summary>
public static class MeasurementComparison
{
    /// <summary>
    /// Every point that keeps the two from being compared; none when they can be. The size of the base is not one, since a series compares a campaign with itself as it grows, and neither is
    /// the domain: each has a taxonomy of its own, so its version is only looked at between measurements of one domain.
    /// </summary>
    /// <param name="first">What was declared about one.</param>
    /// <param name="second">What was declared about the other.</param>
    public static IReadOnlyList<MeasurementPoint> PreventedBy(MeasurementBase first, MeasurementBase second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        (bool Differs, MeasurementPoint Point)[] points =
        [
            (first.DomainId == second.DomainId && first.TaxonomyVersion != second.TaxonomyVersion, MeasurementPoint.Taxonomy),
            (first.Unit != second.Unit, MeasurementPoint.Unit),
            (first.EveryReplicated != second.EveryReplicated, MeasurementPoint.Replicated),
            (first.Credit != second.Credit, MeasurementPoint.Credit),
            (first.Distance != second.Distance, MeasurementPoint.Distance),
            (first.Suggestion != second.Suggestion, MeasurementPoint.Suggestion),
            (first.DecimalPlaces != second.DecimalPlaces, MeasurementPoint.Rounding),
        ];
        return [.. points.Where(point => point.Differs).Select(point => point.Point)];
    }
}
