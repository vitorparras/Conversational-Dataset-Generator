namespace Core.Agreement;

/// <summary>
/// What may be told of the counts of an opinion: nothing small, nothing that changed by a few items since another opinion of the campaign, and nothing that gives either back by a sum the progress or
/// the opinion itself tells. What the opinion held back when it was given stays back.
/// </summary>
public static class ReadinessDisclosure
{
    private const string Settled = "settled";
    private const string Resolved = "resolved";
    private const string Missing = "missing";
    private const string Open = "open";

    /// <param name="given">The counts of every opinion of the campaign, the one to tell last.</param>
    /// <param name="limit">The limit of the small slice of the domain.</param>
    public static ShownReadiness Of(IReadOnlyList<ReadinessCounts> given, int limit)
    {
        ArgumentNullException.ThrowIfNull(given);
        TrackedCount Tracked(Func<ReadinessCounts, int> count) => new([.. given.Select(count)], limit);

        var last = given[^1];
        var reasons = given.SelectMany(counts => counts.Excluded.Keys).Distinct().Order(StringComparer.Ordinal)
            .Select(reason => KeyValuePair.Create(reason, Tracked(counts => counts.Excluded.GetValueOrDefault(reason)))).ToList();
        List<KeyValuePair<string, TrackedCount>> places =
        [
            .. reasons, new(Resolved, Tracked(counts => counts.Resolved)), new(Settled, Tracked(counts => counts.Settled)),
            new(Missing, Tracked(counts => counts.Unread + counts.Partial)), new(Open, Tracked(counts => counts.Open)),
        ];

        // The progress tells what is decided and what waits another reading: with those known, each of the ones still pending gives back the others, and all of them the decided.
        var decided = TrackedCount.Sum([.. places.Where(place => place.Key is not (Missing or Open or ReadinessItem.Emptied)).Select(place => place.Value)]);
        TrackedCount[] beside = [Tracked(counts => counts.Unread), Tracked(counts => counts.Partial), decided];

        // The settled are never told, so they are among the hidden from the start.
        HashSet<string> hidden = [Settled];
        if (!last.PendingToldAlike || Array.Exists(beside, Tells))
        {
            hidden.UnionWith([Missing, Open]);
        }

        if (!last.ItemsToldAlike)
        {
            _ = hidden.Add(ReadinessItem.Emptied);
        }

        // The progress tells the items with their text and the campaign never changes, so the reasons give back the items, and all the ones left out give them back between two opinions.
        var items = Tracked(counts => counts.Settled + counts.Resolved + counts.Unread + counts.Partial + counts.Open);
        var stated = Tracked(counts => counts.Excluded.Where(reason => reason.Key != ReadinessItem.Emptied).Sum(reason => reason.Value));
        Sum[] sums =
        [
            new(place => place is not (Settled or Missing or ReadinessItem.Emptied), false),
            new(place => place is not (Settled or Missing or Open or Resolved), Tells(Tracked(counts => counts.Excluded.Values.Sum()))),
            new(place => place is not (Settled or Missing or Open or Resolved or ReadinessItem.Emptied), Tells(items) || Tells(stated)),
            new(place => place is not (Missing or Open or ReadinessItem.Emptied), !last.PendingToldAlike),
            new(place => place is not ReadinessItem.Emptied, !last.ItemsToldAlike),
        ];
        Close(places, hidden, sums);

        // The items of the set and the ones left out add up to the campaign, so a reason hidden takes the items along.
        var tellsItems = last.ItemsToldAlike && !Tells(items) && !reasons.Exists(reason => hidden.Contains(reason.Key));
        return new ShownReadiness(
            last.Held > 2 || hidden.Contains(Missing) ? null : last.Unread + last.Partial,
            last.Held > 2 || hidden.Contains(Open) ? null : last.Open,
            last.Held > 0 || hidden.Contains(Resolved) ? null : last.Resolved,
            last.Held == 0 && tellsItems ? items.Now : null,
            [.. reasons.Select(reason => KeyValuePair.Create(reason.Key, (last.Held > 1 && reason.Key != ReadinessItem.Emptied) || hidden.Contains(reason.Key) ? null : (int?)reason.Value.Now))]);
    }

    /// <summary>
    /// Has the places hidden take others along, until none is given back by a sum known: of the ones that diverged, which the agreement on the whole set gives away; of the ones left out; of the ones
    /// decided and of all with their text, which the progress tells.
    /// </summary>
    private static void Close(List<KeyValuePair<string, TrackedCount>> places, HashSet<string> hidden, Sum[] sums)
    {
        int before;
        do
        {
            before = hidden.Count;
            foreach (var sum in sums)
            {
                Take(places.FindAll(place => sum.Adds(place.Key)), hidden, sum.Some);
            }

            // Each of the pending gives back the other.
            if (hidden.Contains(Missing) || hidden.Contains(Open))
            {
                hidden.UnionWith([Missing, Open]);
            }
        }
        while (hidden.Count > before);
    }

    /// <summary>Hides, of the places of a sum, the ones that tell and then the smallest of the others, a place that fell to none included, until what is hidden adds up to what tells nothing.</summary>
    private static void Take(List<KeyValuePair<string, TrackedCount>> places, HashSet<string> hidden, bool some)
    {
        hidden.UnionWith(places.Where(place => Tells(place.Value)).Select(place => place.Key));
        var others = places.FindAll(place => !hidden.Contains(place.Key) && WasAny(place.Value));
        foreach (var next in others.OrderBy(place => place.Value.Now).ThenBy(place => place.Key, StringComparer.Ordinal))
        {
            var taken = places.FindAll(place => hidden.Contains(place.Key));

            // The progress may give the pending away, so they cover no other.
            var covers = taken.FindAll(place => place.Key is not (Missing or Open));
            if (!GivenBack(taken) && !GivenBack(covers) && !(some && !taken.Exists(place => WasAny(place.Value))))
            {
                break;
            }

            _ = hidden.Add(next.Key);
        }
    }

    private static bool GivenBack(List<KeyValuePair<string, TrackedCount>> places) => places.Count > 0 && Tells(TrackedCount.Sum([.. places.Select(place => place.Value)]));

    /// <summary>Whether telling it gives away a few items, now or in an opinion before, where it was hidden for being small.</summary>
    private static bool Tells(TrackedCount count) => count.GivesAway || count.Readings.Any(before => before > 0 && before < count.Limit);

    private static bool WasAny(TrackedCount count) => count.Readings.Any(before => before > 0);

    /// <summary>A sum somebody knows: the places it adds, and whether one of them has to be hidden, because with all told it would give away something else.</summary>
    private sealed record Sum(Func<string, bool> Adds, bool Some);
}
