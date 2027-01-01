namespace Core.Ingestion.Contracts.Measuring;

/// <summary>Where an item stands in a campaign, in what the screens tell apart.</summary>
/// <param name="Stage">How far its reading went.</param>
/// <param name="Undecided">Whether somebody does not decide it.</param>
/// <param name="Diverged">Whether the two readings diverge.</param>
/// <param name="Repeated">Whether another occurrence of the same message stands for it.</param>
/// <param name="Left">Whether the opinion leaves it out of the set once nothing is left to read or to resolve.</param>
/// <param name="Chosen">Whether it is left out because its resolution chose a reading that did not decide, which an opinion may count as resolved.</param>
/// <param name="Emptied">Whether its text is gone: the campaign counts it no more, and a measurement still does.</param>
internal readonly record struct ItemStanding(ItemStage Stage, bool Undecided = false, bool Diverged = false, bool Repeated = false, bool Left = false, bool Chosen = false, bool Emptied = false)
{
    public bool IsDecided => Stage is ItemStage.Alone or ItemStage.Resolved || (Stage is ItemStage.Compared && !Diverged);

    public bool IsWaiting => Stage is ItemStage.Waiting;

    public bool IsTwice => Stage is ItemStage.Compared or ItemStage.Resolved;

    public bool IsSingle => Stage is ItemStage.Alone or ItemStage.Waiting;

    public bool IsLeftOut => IsDecided && Left;

    public bool IsOpen => Stage is ItemStage.Compared && Diverged;

    /// <summary>
    /// Every way an item may go over so many moments, one standing for each: the stages never go back, and what is told of the readings is of the item from the start.
    /// </summary>
    /// <param name="moments">How many moments.</param>
    /// <param name="everyoneTwice">Whether every item of the campaign is of two people.</param>
    /// <param name="fewer">The moments that have fewer items than the one before: by each, an item may have been emptied, and stops where it got.</param>
    public static IReadOnlyList<ItemStanding[]> Paths(int moments, bool everyoneTwice, params IReadOnlyList<int> fewer)
    {
        bool[] either = [false, true];

        // Two who did not decide alike leave the item out, and a resolution may too; two who decided alike never do. Out for another reason, the first count as resolved ones that stay.
        var pairs =
            from undecided in either
            from diverged in either
            from repeated in either
            from left in diverged ? either : [undecided]
            from chosen in undecided && diverged && left ? either : [false]
            select ((ItemStage[])[ItemStage.Unread, ItemStage.Waiting, ItemStage.Compared, .. diverged ? [ItemStage.Resolved] : Array.Empty<ItemStage>()])
                .Select(stage => new ItemStanding(stage, undecided, diverged, repeated, left, chosen)).ToArray();
        var alone = either.Where(_ => !everyoneTwice).Select(left => (ItemStanding[])[new(ItemStage.Unread), new(ItemStage.Alone, Left: left)]);
        return [.. pairs.Concat(alone).SelectMany(stages => Along(stages, moments)).SelectMany(way => fewer.Select(from => EmptiedFrom(way, from)).Prepend(way))];
    }

    private static ItemStanding[] EmptiedFrom(ItemStanding[] way, int from) => [.. way[..from], .. Enumerable.Repeat(way[from] with { Emptied = true }, way.Length - from)];

    private static IEnumerable<ItemStanding[]> Along(ItemStanding[] stages, int moments) =>
        moments == 0 ? [[]] : stages.SelectMany((stage, from) => Along(stages[from..], moments - 1).Select(rest => (ItemStanding[])[stage, .. rest]));
}
