namespace Core.Agreement;

/// <summary>The counts of an opinion as the screen may tell them; none in the place of one that is hidden.</summary>
/// <param name="Missing">The items that lack a reading.</param>
/// <param name="Open">The items whose divergence waits.</param>
/// <param name="Resolved">The items whose divergence was resolved by choosing a reading that decided.</param>
/// <param name="Items">The items of the set, without the ones left out.</param>
/// <param name="Excluded">The items left out, by the code of the reason, without the ones emptied.</param>
public sealed record ShownReadiness(int? Missing, int? Open, int? Resolved, int? Items, IReadOnlyList<KeyValuePair<string, int?>> Excluded)
{
    /// <summary>All the items left out with their text; none when any reason is hidden, since the rest would give it back.</summary>
    public int? ExcludedInAll => Excluded.All(reason => reason.Value is not null) ? Excluded.Sum(reason => reason.Value) : null;
}
