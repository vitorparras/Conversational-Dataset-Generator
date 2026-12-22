using CsCheck;

namespace Core.Tests.Properties.Measuring;

/// <summary>A drawn campaign: its items, whether they are all of two people, and the moments the progress is read or the agreement is measured, in order.</summary>
internal sealed record DrawnCampaign(IReadOnlyList<DrawnItem> Items, bool EveryoneTwice, IReadOnlyList<(double Moment, bool Measures)> Visits)
{
    internal static readonly Gen<DrawnCampaign> Drawn =
        from count in Gen.Int[40, 400]
        from pairPercent in Gen.OneOf(20, 30, 50, 100)
        from diverged in Gen.Double[0.03, 0.35]
        from undecided in Gen.OneOf(0, 0, 0.02, 0.06)
        from repeated in Gen.OneOf(0, 0, 0.03, 0.1)
        from soon in Gen.OneOf(0.2, 1)
        from resolves in Gen.OneOf(0.05, 0.3)
        from items in ItemsOf(count, pairPercent, [diverged, undecided, repeated, soon, resolves])
        from visits in VisitsOf
        select new DrawnCampaign(items, pairPercent == 100, visits);

    // Three readings and two measurements in any order, one often made at the very moment of the one before it, which is when the screens tell the same items.
    private static Gen<(double Moment, bool Measures)[]> VisitsOf =>
        from moments in Gen.Double[0.15, 1.6].Array[5]
        from order in Gen.Shuffle(new[] { false, false, false, true, true })
        from together in Gen.Bool.Array[5]
        select Together([.. moments.Order()], order, together);

    internal IReadOnlyList<Standing> At(double moment) => [.. Items.Select(item => item.At(moment))];

    private static Gen<DrawnItem[]> ItemsOf(int count, int pairPercent, double[] rates) =>
        Gen.Double[0, 1].Array[6].Array[count].Select(draws => draws.Select((draw, index) => Item(draw, index * 100 < count * pairPercent, rates)).ToArray());

    private static DrawnItem Item(double[] draw, bool ofTwo, double[] rates)
    {
        var second = draw[0] + ((1 - draw[0]) * draw[1] * rates[3]);
        var kind = ofTwo ? new Standing(true, 0, draw[3] < rates[1], draw[2] < rates[0], draw[4] < rates[2]) : default;
        return new DrawnItem(kind, draw[0], second, second - (rates[4] * Math.Log(1 - (draw[5] * 0.999))));
    }

    private static (double Moment, bool Measures)[] Together(double[] moments, bool[] order, bool[] together)
    {
        var visits = moments.Zip(order).ToArray();
        for (var visit = 1; visit < visits.Length; visit++)
        {
            var sameMoment = together[visit] && visits[visit].Second != visits[visit - 1].Second;
            visits[visit].First = sameMoment ? visits[visit - 1].First : visits[visit].First;
        }

        return visits;
    }
}
