namespace Core.Tests.Properties.Measuring;

/// <summary>What a drawn campaign gives back that the rule is known not to hide.</summary>
internal enum PassedOver
{
    /// <summary>Nothing: what was found is a leak.</summary>
    None,

    /// <summary>That nobody else went the ways of a few already told, save when it says that the few divergences the agreement tells are all still open. Accepted in decision 0098.</summary>
    StillTheSameFew,

    /// <summary>One item that comes only by taking some screens of the same counts as of one moment and others as of two. Accepted in decision 0096.</summary>
    MomentsMixed,

    /// <summary>The very items a yes of an opinion before already gave back, the screens of the same counts being of one moment. Accepted in decision 0096, from what decision 0094 leaves to the yes.</summary>
    AlreadyByAYes,

    /// <summary>What comes only when an item somebody had read was emptied before the first total still told: a measurement counts it, no total fell, and the rule takes the screens as not agreeing. Accepted in decision 0098.</summary>
    EmptiedUnseen,
}

/// <summary>Reads the numbers of the screens as the rule does, to tell what it is known not to hide from a leak.</summary>
internal static class ScreensRead
{
    /// <summary>Which of the kinds all that was found is, by trying the sums again: with the screens of the same counts all of one moment, and with every screen of a moment of its own.</summary>
    /// <param name="found">What the sums gave back.</param>
    /// <param name="numbers">What the screens tell.</param>
    /// <param name="campaign">The campaign they tell of.</param>
    /// <param name="attack">The sums to try.</param>
    internal static PassedOver KindOf(IReadOnlyList<GivenBack> found, IReadOnlyList<ToldNumber> numbers, DrawnCampaign campaign, Func<IReadOnlyList<ToldNumber>, IReadOnlyList<GivenBack>> attack)
    {
        var kind = KindOfWhole(found, numbers, campaign, attack);
        var first = numbers.Where(number => number.Screen is not Visited.Agreement).Select(number => number.Moment).DefaultIfEmpty(double.NegativeInfinity).Min();
        return kind is PassedOver.None && campaign.At(first).Any(item => item is { Gone: true, Stage: > 0 }) ? PassedOver.EmptiedUnseen : kind;
    }

    private static PassedOver KindOfWhole(IReadOnlyList<GivenBack> found, IReadOnlyList<ToldNumber> numbers, DrawnCampaign campaign, Func<IReadOnlyList<ToldNumber>, IReadOnlyList<GivenBack>> attack)
    {
        if (found.All(one => one.StillTheSameFew))
        {
            return PassedOver.StillTheSameFew;
        }

        var visitsAt = campaign.Visits.Index().ToLookup(visit => visit.Item.Moment);
        double[] moments = [.. numbers.Select(number => number.Moment).Distinct().Order()];
        var first = moments.ToDictionary(moment => moment, moment => moments.First(other => CountsAt(other) == CountsAt(moment)));
        ToldNumber[] together = [.. numbers.Select(number => number with { Moment = first[number.Moment] })];
        ToldNumber[] apart = [.. numbers.GroupBy(PlaceOf).OrderBy(screen => screen.Key).SelectMany((screen, at) => screen.Select(number => number with { Moment = at }))];
        if (!attack(together).All(one => one.StillTheSameFew))
        {
            return PassedOver.None;
        }

        if (attack(apart).All(one => one.StillTheSameFew))
        {
            // More than one item that was not known is not what decision 0096 accepts of these.
            return found.All(one => one.StillTheSameFew || one.New == 1) ? PassedOver.MomentsMixed : PassedOver.None;
        }

        // What the screens before told, and the yes of an opinion before the last, which only here is still looked for.
        ToldNumber[] before = [.. together.Where((number, at) => number.Settled && (!number.IsYes || numbers[at].Moment < moments[^1])).Select(number => number with { Settled = !number.IsYes })];
        var byAYes = attack(before).Select(one => (one.Told, ItemsOf(one))).ToHashSet();
        return found.All(one => one.StillTheSameFew || byAYes.Contains((one.Told, ItemsOf(one)))) ? PassedOver.AlreadyByAYes : PassedOver.None;

        // The items of the campaign that make the group: each number is true of them, so the group is the ones the sum counts once.
        string ItemsOf(GivenBack one) =>
            string.Join(',', campaign.Items.Index().Where(item => one.TimesOf(item.Item) == 1).Select(item => item.Index));

        (int, int, int, int) CountsAt(double moment)
        {
            var items = campaign.At(moment);
            return (items.Count(item => item.Decided), items.Count(item => item.Waiting), items.Count(item => !item.Gone && item.Twice), items.Count(item => !item.Gone));
        }

        // The place of its screen among the visits; the opinion reads the progress again just before it.
        double PlaceOf(ToldNumber number)
        {
            var own = visitsAt[number.Moment].Where(visit => visit.Item.Screen == number.Screen).Select(visit => (double)visit.Index);
            return own.Concat(visitsAt[number.Moment].Where(visit => visit.Item.Screen is Visited.Opinion).Select(visit => visit.Index - 0.5)).First();
        }
    }
}
