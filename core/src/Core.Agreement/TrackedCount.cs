namespace Core.Agreement;

/// <summary>A count as each measurement of a campaign gave it, the last being the one told.</summary>
internal sealed record TrackedCount(IReadOnlyList<int> Readings, int Limit)
{
    public int Now => Readings[^1];

    /// <summary>Zero is not small: it says nothing of any item.</summary>
    public bool IsSmall => Now > 0 && Now < Limit;

    /// <summary>Whether a few of the items counted may have taken the place of others since a measurement before, which the count does not say and what is calculated over it may.</summary>
    public bool Exchanged { get; init; }

    /// <summary>Whether telling it gives away a few items, by itself or by the difference to any measurement before.</summary>
    public bool GivesAway => IsSmall || Exchanged || Readings.Any(before => before != Now && Math.Abs(Now - before) < Limit);

    public TrackedCount Minus(TrackedCount other) => this with { Readings = [.. Readings.Zip(other.Readings, (one, less) => one - less)] };

    public static TrackedCount Sum(IReadOnlyCollection<TrackedCount> counts) =>
        counts.Aggregate((sum, count) => sum with { Readings = [.. sum.Readings.Zip(count.Readings, (one, more) => one + more)] });

    public ShownResult Shown(Fraction? value, bool hidden = false)
    {
        if (hidden || GivesAway)
        {
            // Of a sum that is known, which of the hidden ones is the small one would narrow them to a single answer.
            return new ShownResult(null, null, IsSmall && !hidden ? Concealment.Small : Concealment.Together);
        }

        return new ShownResult(value, Now, Concealment.None);
    }
}
