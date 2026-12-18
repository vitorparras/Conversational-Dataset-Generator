namespace Core.Agreement;

/// <summary>Measures how much the readings of a campaign coincide along each dimension, against the values the domain declared for it.</summary>
public static class DimensionMeasure
{
    /// <exception cref="ArgumentException">The readings are refused by the observed agreement, or one has a value the domain did not declare.</exception>
    public static DimensionsAgreement Of(IReadOnlyCollection<ItemReading> readings, ReplicatedCounting counting, IReadOnlyCollection<MeasuredAxis> axes)
    {
        if (readings.SelectMany(reading => reading.Dimensions).Any(given => !axes.Any(axis => axis.Axis == given.Key && axis.Values.Contains(given.Value))))
        {
            throw new ArgumentException("A reading has a value no dimension of the domain admits.", nameof(readings));
        }

        var measured = MeasuredItems.Select(readings, counting);
        return new DimensionsAgreement(measured.Base, [.. axes.Select(axis => Along(axis, measured.Items))]);
    }

    private static DimensionAgreement Along(MeasuredAxis axis, IReadOnlyList<IReadOnlyList<ItemReading>> items)
    {
        var valued = items.Where(item => item.All(reading => reading.Dimensions.ContainsKey(axis.Axis))).ToList();
        return new DimensionAgreement(
            axis,
            PairCredit.Observed(
                AgreementKind.Dimension, CreditFunction.Equality, valued, pair => PairCredit.Whole(pair.First.Dimensions[axis.Axis] == pair.Second.Dimensions[axis.Axis])),
            WithoutValue: items.Count - valued.Count);
    }
}
