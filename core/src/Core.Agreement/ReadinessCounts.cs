namespace Core.Agreement;

/// <summary>How many items of the campaign stood in each place when the opinion was given, as counted: what may be told of them is for <see cref="ReadinessDisclosure"/>.</summary>
public sealed record ReadinessCounts
{
    /// <summary>What an item left out is counted under when nothing recorded says why.</summary>
    public const string Unstated = "unstated";

    public int Settled { get; init; }

    public int Unread { get; init; }

    public int Partial { get; init; }

    public int Open { get; init; }

    public int Resolved { get; init; }

    /// <summary>The items left out, by the code of the reason.</summary>
    public IReadOnlyDictionary<string, int> Excluded { get; init; } = new Dictionary<string, int>();

    /// <summary>Whether the items whose resolution chose a reading that did not decide are among the ones left out; in an opinion kept before this was, they are among the resolved.</summary>
    public bool LeavesChosenOut { get; init; }

    /// <summary>Whether the progress told the same of what was still to read or to resolve, so that the two side by side differ in nothing.</summary>
    public bool PendingToldAlike { get; init; }

    /// <summary>Whether the progress told as many items with their text.</summary>
    public bool ItemsToldAlike { get; init; }

    /// <summary>The items read more than once, as the progress told them; none when it hid them.</summary>
    public long? ReadTwice { get; init; }

    /// <summary>The items with their text read more than once, as counted; none in an opinion kept before this was.</summary>
    public int? Twice { get; init; }

    /// <summary>
    /// How far its screen holds the counts back because of what the other screens had told: from 1, the items of the set and the resolved; from 2, also the ones left out; at 3, also the ones pending.
    /// </summary>
    public int Held { get; init; }

    internal static ReadinessCounts Of(ReadinessFacts facts)
    {
        var items = facts.Items ?? [];
        int In(ItemReadiness state) => items.Count(item => item.State == state);
        var counts = new ReadinessCounts
        {
            Settled = In(ItemReadiness.Settled),
            Unread = In(ItemReadiness.Unread),
            Partial = In(ItemReadiness.Partial),
            Open = In(ItemReadiness.Open),
            Resolved = In(ItemReadiness.Resolved),
            Excluded = items.Where(item => item.State is ItemReadiness.Excluded).CountBy(item => item.Reason ?? Unstated).OrderBy(reason => reason.Key, StringComparer.Ordinal).ToDictionary(),
            LeavesChosenOut = true,
            ReadTwice = facts.ReadTwice,
            Twice = items.Count(item => item is { IsEmptied: false, Readers: > 1 }),
        };
        var withText = items.Count(item => !item.IsEmptied);
        var pending = counts.Unread + counts.Partial + counts.Open;
        return counts with
        {
            PendingToldAlike = facts.Told == new ToldProgress(withText - pending, counts.Partial, withText),
            ItemsToldAlike = facts.Told?.Items == withText
        };
    }
}
