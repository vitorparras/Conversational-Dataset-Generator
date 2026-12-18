namespace Core.Agreement;

/// <summary>Measures how much the readings of a campaign coincide on the stretch marked, within the tolerance the campaign declared.</summary>
public static class BoundaryMeasure
{
    /// <exception cref="ArgumentException">The readings are refused by the observed agreement, or a decision on an item has no span, or one that holds nothing.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The tolerance is negative.</exception>
    public static BoundaryAgreement Of(IReadOnlyCollection<ItemReading> readings, ReplicatedCounting counting, int tolerance)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(tolerance);
        if (readings.Any(reading => reading is { Item: not null, Principal: not null } && !HoldsText(reading.Span)))
        {
            throw new ArgumentException("A decision on an item has no span that holds text.", nameof(readings));
        }

        var measured = MeasuredItems.Select(readings, counting);
        var compared = measured.Items.Select(item => item.Where(reading => !reading.Span!.Stale).ToList()).Where(item => item.Count > 1).ToList();
        return new BoundaryAgreement(
            measured.Base,
            tolerance,
            PairCredit.Observed(AgreementKind.Boundary, CreditFunction.WithinTolerance, compared, pair => PairCredit.Whole(Within(tolerance, pair.First.Span!, pair.Second.Span!))),
            Stale: measured.Items.Sum(item => item.Count(reading => reading.Span!.Stale)));
    }

    private static bool HoldsText(ReadingSpan? span) => span is { Start: >= 0 } && span.Start < span.End;

    private static bool Within(int tolerance, ReadingSpan first, ReadingSpan second) =>
        Math.Abs(first.Start - second.Start) <= tolerance && Math.Abs(first.End - second.End) <= tolerance;
}
