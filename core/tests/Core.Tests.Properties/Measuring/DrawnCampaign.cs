using CsCheck;

namespace Core.Tests.Properties.Measuring;

/// <summary>The screens that tell the counts of a campaign.</summary>
internal enum Visited
{
    Progress,
    Agreement,
    Opinion,
}

/// <summary>A drawn campaign: its items, whether they are all of two people, and the moments the progress is read, the agreement is measured or the opinion is given, in order.</summary>
internal sealed record DrawnCampaign(IReadOnlyList<DrawnItem> Items, bool EveryoneTwice, IReadOnlyList<(double Moment, Visited Screen)> Visits)
{
    // Three readings and two measurements.
    internal static readonly Gen<DrawnCampaign> Drawn = Of([Visited.Progress, Visited.Progress, Visited.Progress, Visited.Agreement, Visited.Agreement], 1.6);

    /// <summary>With opinions among them, up to when nothing is left to read or to resolve.</summary>
    internal static readonly Gen<DrawnCampaign> Judged = Of([Visited.Progress, Visited.Progress, Visited.Agreement, Visited.Agreement, Visited.Opinion, Visited.Opinion], 2.2);

    /// <summary>Closed when a few items more than the ones first measured were read, fewer than ten, and visited again after that, with the last measurement among them.</summary>
    internal static readonly Gen<DrawnCampaign> Closing =
        from campaign in Of([Visited.Progress, Visited.Agreement, Visited.Progress, Visited.Opinion], 1.2)
        from more in Gen.Int[1, 9]
        from last in Even(0, 0.3)
        from judged in Even(0, 0.3)
        select campaign.ClosedAfter(more, last, judged);

    /// <summary>The same campaigns with the text of some items emptied, one by one or all at once, from the first visit on or, of the closed ones, only after they are closed.</summary>
    internal static Gen<DrawnCampaign> Emptied(Gen<DrawnCampaign> campaigns, bool afterClosed = false) =>
        from campaign in campaigns
        from many in Gen.OneOf(1, 3, 8, 20, 40)
        from which in Gen.Int[0, campaign.Items.Count - 1].Array[many]
        from times in Even(afterClosed ? campaign.Closed : campaign.Visits[0].Moment, campaign.Visits[^1].Moment).Array[many]
        from together in Gen.Bool
        let gone = which.Zip(times).GroupBy(one => one.First).ToDictionary(one => one.Key, one => together ? times[0] : one.First().Second)
        select campaign with { Items = [.. campaign.Items.Select((item, at) => gone.TryGetValue(at, out var time) ? item with { Emptied = time } : item)] };

    /// <summary>The campaigns with opinions whose first one counts as resolved the items whose resolution chose a reading that did not decide, in half of them with every item a resolution left out being one of these.</summary>
    internal static readonly Gen<DrawnCampaign> Recounted =
        from campaign in Gen.OneOf(Judged, Closing, Emptied(Judged))
        from every in Gen.Bool
        select campaign with
        {
            OldOpinions = 1,
            Items = [.. campaign.Items.Select(item => every && item.Kind is { Diverged: true, Reason: > 0 } ? item with { Kind = item.Kind with { Undecided = true } } : item)],
        };

    /// <summary>How many of its opinions, the first ones, count as resolved the items whose resolution chose a reading that did not decide.</summary>
    internal int OldOpinions { get; init; }

    /// <summary>When it is closed: from then on nothing more is read, a divergence may still be resolved and a measurement is never too close to the last.</summary>
    internal double Closed { get; init; } = double.PositiveInfinity;

    /// <summary>The share of its pairs drawn to diverge; how many did is around it.</summary>
    internal double Diverging { get; private init; }

    internal IReadOnlyList<Standing> At(double moment) => [.. Items.Select(item => item.At(moment))];

    private DrawnCampaign ClosedAfter(int more, double last, double judged)
    {
        var measured = Visits.First(visit => visit.Screen is Visited.Agreement).Moment;
        var closed = Items.Select(item => item.Kind.OfTwo ? item.Second : item.First).Where(read => read > measured).Order().Take(more).Append(measured).Max();
        return this with
        {
            Closed = closed,
            Items = [.. Items.Select(item => item with
            {
                First = item.First > closed ? double.PositiveInfinity : item.First,
                Second = item.Second > closed ? double.PositiveInfinity : item.Second,
                Resolved = item.Second > closed ? double.PositiveInfinity : item.Resolved,
            })],
            Visits = [.. Visits.Append((closed + last, Visited.Agreement)).Append((closed + last + judged, Visited.Opinion)).OrderBy(visit => visit.Item1)],
        };
    }

    private static Gen<DrawnCampaign> Of(Visited[] screens, double until) =>
        from count in Gen.Int[40, 400]
        from pairPercent in Gen.OneOf(20, 30, 50, 100)
        from diverged in Even(0.03, 0.35)
        from undecided in Gen.OneOf(0, 0, 0.02, 0.06)
        from repeated in Gen.OneOf(0, 0, 0.03, 0.1)
        from soon in Gen.OneOf(0.2, 1)
        from resolves in Gen.OneOf(0.05, 0.3)
        from items in ItemsOf(count, pairPercent, [diverged, undecided, repeated, soon, resolves])
        from visits in VisitsOf(screens, until)
        select new DrawnCampaign(items, pairPercent == 100, visits) { Diverging = diverged };

    // In any order, one often at the very moment of the one before it, which is when the screens tell the same items.
    private static Gen<(double Moment, Visited Screen)[]> VisitsOf(Visited[] screens, double until) =>
        from moments in Even(0.15, until).Array[screens.Length]
        from order in Gen.Shuffle(screens)
        from together in Gen.Bool.Array[screens.Length]
        select Together([.. moments.Order()], order, together);

    private static Gen<DrawnItem[]> ItemsOf(int count, int pairPercent, double[] rates) =>
        Even(0, 1).Array[6].Array[count].Select(draws => draws.Select((draw, index) => Item(draw, index * 100 < count * pairPercent, rates)).ToArray());

    private static DrawnItem Item(double[] draw, bool ofTwo, double[] rates)
    {
        var second = draw[0] + ((1 - draw[0]) * draw[1] * rates[3]);

        // The draws that already chose something else choose whether it is left out, and why.
        var reason = 1 + (draw[5] < 0.7 ? 0 : 1);
        var (undecided, diverged) = (draw[3] < rates[1], draw[2] < rates[0]);
        var leftOut = ofTwo && diverged ? draw[3] < 0.2 : undecided;
        var why = leftOut ? reason : 0;
        var kind = ofTwo ? new Standing(true, 0, undecided, diverged, draw[4] < rates[2], why) : default(Standing) with { Reason = why };
        return new DrawnItem(kind, draw[0], second, second - (rates[4] * Math.Log(1 - (draw[5] * 0.999))));
    }

    private static (double Moment, Visited Screen)[] Together(double[] moments, Visited[] order, bool[] together)
    {
        var visits = moments.Zip(order).ToArray();
        for (var visit = 1; visit < visits.Length; visit++)
        {
            var sameMoment = together[visit] && visits[visit].Second != visits[visit - 1].Second;
            visits[visit].First = sameMoment ? visits[visit - 1].First : visits[visit].First;
        }

        return visits;
    }

    // Gen.Double[from, to] favours whole numbers, short fractions and next to nothing.
    private static Gen<double> Even(double from, double to) => Gen.Double.Unit.Select(drawn => from + ((to - from) * drawn));
}
