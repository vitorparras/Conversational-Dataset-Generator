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

    /// <summary>The very items a yes of the opinion already gave back on a screen before, the screens of the same counts being of one moment. Accepted in decision 0096, from what decision 0094 leaves to the yes.</summary>
    AlreadyByAYes,

    /// <summary>What comes only when an item somebody had read was emptied before the first total still told: a measurement counts it, no total fell, and the rule takes the screens as not agreeing. Without such items the screens give nothing back. Accepted in decision 0098.</summary>
    EmptiedUnseen,

    /// <summary>The very items a screen already told gave back, which only a sum longer than the ones tried tells: with the longer ones too, no group is given back.</summary>
    SameByALongerSum,
}

/// <summary>Reads the numbers of the screens as the rule does, to tell what it is known not to hide from a leak.</summary>
internal static class ScreensRead
{
    /// <summary>Which of the kinds all that was found is, by trying the sums again: with the screens of the same counts all of one moment, and with every screen of a moment of its own.</summary>
    /// <param name="found">What the sums gave back.</param>
    /// <param name="numbers">What the screens tell.</param>
    /// <param name="campaign">The campaign they tell of.</param>
    /// <param name="attack">The sums to try.</param>
    /// <param name="leaks">Whether the screens of another campaign, visited as this one, leak.</param>
    internal static PassedOver KindOf(
        IReadOnlyList<GivenBack> found, IReadOnlyList<ToldNumber> numbers, DrawnCampaign campaign, Func<IReadOnlyList<ToldNumber>, IReadOnlyList<GivenBack>> attack, Func<DrawnCampaign, bool> leaks)
    {
        var kind = KindOfWhole(found, numbers, campaign, attack);
        // The first total told: an opinion tells none, so it does not say that an item emptied before it is gone. With no total told, the first screen but the agreement.
        var first = numbers.Where(number => number.Screen is not Visited.Agreement).OrderByDescending(number => number.IsTotal).ThenBy(number => number.Moment).Select(number => number.Moment).DefaultIfEmpty(double.NegativeInfinity).First();
        DrawnItem[] seen = [.. campaign.Items.Where(item => item.At(first) is not { Gone: true, Stage: > 0 })];

        // The rule run again without them tells whether they are the cause. Whoever reads how many were emptied knows of them.
        return kind is PassedOver.None && !found.Any(one => one.Terms.Any(term => term.Number.Name is ToldNumber.Emptied)) && seen.Length < campaign.Items.Count && !leaks(campaign with { Items = seen }) ? PassedOver.EmptiedUnseen : kind;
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

        // More than one item that was not known is not what decision 0096 accepts of these, unless a yes had given them.
        if (attack(apart).All(one => one.StillTheSameFew) && found.All(one => one.StillTheSameFew || one.New == 1))
        {
            return PassedOver.MomentsMixed;
        }

        // What the screens before told, with their yes, which only here is still looked for.
        ToldNumber[] before = [.. together.Where(number => number.ToldBefore).Select(number => number with { Settled = !number.IsYes })];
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
