namespace Core.Ingestion.Contracts.Measuring;

/// <summary>
/// Whether the counts several screens told of one campaign, added to and subtracted from one another, give back how many items a small group has: one or more, and fewer than the limit. A group is a set of
/// the ways an item may go over the moments of the screens, so a difference that is small by coincidence, and counts no item, is none.
/// </summary>
public sealed class SmallGroups
{
    // The counts are whole and the elimination divides by small whole numbers.
    private const double Close = 1e-6;

    private readonly bool everyoneTwice;

    // Every candidate of a screen is weighed over the same ways.
    private readonly Dictionary<string, IReadOnlyList<ItemStanding[]>> paths = [];

    /// <summary>The groups of a campaign.</summary>
    /// <param name="everyoneTwice">Whether every item of the campaign is of two people.</param>
    /// <param name="limit">The limit of the small slice of the domain, one at least.</param>
    public SmallGroups(bool everyoneTwice, int limit)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        this.everyoneTwice = everyoneTwice;
        Limit = limit;
    }

    /// <summary>The limit of the small slice of the domain.</summary>
    public int Limit { get; }

    /// <summary>
    /// Whether a screen, put together with the others, gives back the count of a small group. What the agreement gives back by itself is weighed when a measurement is kept, and what the
    /// others already give back no longer depends on the screen: neither is of it.
    /// </summary>
    /// <param name="others">What each screen before it told; the ones of each kind in the order they came.</param>
    /// <param name="screen">What the screen would tell.</param>
    public bool GivenBackBy(IReadOnlyCollection<CampaignScreen> others, CampaignScreen screen)
    {
        ArgumentNullException.ThrowIfNull(others);
        ArgumentNullException.ThrowIfNull(screen);

        // A screen that told nothing says nothing of its moment either, not even that the total fell since.
        var telling = others.Where(one => one.Numbers().Any());

        // Within a campaign no item comes, and the items decided and the ones read twice only grow: that puts the screens in order.
        CampaignScreen[] ordered = [.. telling.Append(screen).OrderByDescending(one => one.At.Items).ThenBy(one => one.At.Decided + one.At.Twice).ThenBy(one => one.At.Waiting)];
        int[] apart = [.. Enumerable.Range(0, ordered.Length)];

        // Two screens of the same counts may be of one moment, or of two with some items gone each way: whoever reads them may take them as either.
        int[] together = [.. apart.Select(at => Array.FindIndex(ordered, one => MomentOf(one) == MomentOf(ordered[at])))];
        return GivenBackBy(ordered, together, screen) || (!together.SequenceEqual(apart) && Orders(ordered, screen).Any(order => GivenBackBy(order, apart, screen)));
    }

    /// <summary>
    /// Every order the screens may have come in: what is kept of a measurement does not say which other screens of its counts came before it. The ones of one kind stay as given, and the last one last.
    /// </summary>
    private static IEnumerable<CampaignScreen[]> Orders(CampaignScreen[] left, CampaignScreen last) =>
        left is [] ? [[]] : left.TakeWhile(one => MomentOf(one) == MomentOf(left[0])).DistinctBy(KindOf).Where(one => !ReferenceEquals(one, last) || ReferenceEquals(one, left[0]))
            .SelectMany(one => Orders([.. left.Where(other => !ReferenceEquals(other, one))], last).Select(rest => (CampaignScreen[])[one, .. rest]));

    // The agreement measures, and only the opinion tells the counts from the missing on.
    private static (bool Measures, bool Answers) KindOf(CampaignScreen screen) => (screen.Measured is not null, screen.At.Told >= CampaignNumbers.Missing);

    // Whoever reads the screens knows the total fell only by two they told. Without the fall the counts may not add up, and give nothing back: they are weighed with it too.
    private bool GivenBackBy(CampaignScreen[] screens, int[] moments, CampaignScreen last) =>
        new[] { FallsBetween(screens, _ => true), FallsBetween(screens, TellsTheTotal) }.DistinctBy(fewer => string.Join(',', fewer)).Any(fewer => GivenBackBy(screens, moments, last, [.. fewer.Union(SaidToFall(screens)).Order()]));

    private bool GivenBackBy(CampaignScreen[] screens, int[] moments, CampaignScreen last, int[] fewer)
    {
        var numbers = screens.SelectMany((screen, at) => screen.Numbers().Select(number => (Moment: moments[at], number.Counts, number.Told, IsMeasured: screen.Measured is not null, Before: !ReferenceEquals(screen, last)))).ToArray();
        var key = string.Join(',', fewer.Prepend(screens.Length));
        if (!paths.TryGetValue(key, out var every))
        {
            every = ItemStanding.Paths(screens.Length, everyoneTwice, fewer);
            paths.Add(key, every);
        }

        // Ways no count tells apart are one.
        var ways = every.GroupBy(path => new string(Array.ConvertAll(numbers, number => number.Counts(path[number.Moment]) ? '1' : '0'))).ToArray();

        // One row for each count told: one or zero for each way an item may go, by whether it is counted, and at the end the count.
        double[][] rows = [.. numbers.Select((number, row) => (double[])[.. ways.Select(way => way.Key[row] - '0'), number.Told])];
        var all = Weigh(rows);
        if (all is { LeavesSmall: false, Groups: [] })
        {
            return false;
        }

        var before = Weigh([.. rows.Where((_, row) => numbers[row].Before)]);
        if (all.LeavesSmall && !before.LeavesSmall)
        {
            return true;
        }

        // The same group only: one already given back that takes in ways the other screens leave open is another, even of the same count.
        int[][] given = [.. Weigh([.. rows.Where((_, row) => numbers[row].IsMeasured)]).Groups, .. before.Groups];
        var known = given.Select(group => string.Join(',', group.Intersect(all.Open))).ToHashSet();

        // Of the few divergences the agreement gives back, that none was resolved is news: it says how many are open.
        var whole = given.Select(group => string.Join(',', group)).ToHashSet();
        return all.Groups.Exists(group => !known.Contains(string.Join(',', group)) || (!whole.Contains(string.Join(',', group)) && AreOpen(group)));

        bool AreOpen(int[] group) => Enumerable.Range(0, screens.Length).Any(at => Array.TrueForAll(group, way => ways[way].All(path => path[at].IsOpen)));
    }

    private static bool TellsTheTotal(CampaignScreen screen) => screen.Measured is null && screen.At.Told.HasFlag(CampaignNumbers.Items);

    /// <summary>The moments an item may have left the campaign at, by the totals of some screens. It leaves only when its text is emptied, and the total falls with it, at any moment between the two.</summary>
    private static int[] FallsBetween(CampaignScreen[] screens, Func<CampaignScreen, bool> known)
    {
        int[] totals = [.. Enumerable.Range(0, screens.Length).Where(at => known(screens[at]))];
        return [.. totals.Zip(totals.Skip(1)).Where(pair => screens[pair.Second].At.Items < screens[pair.First].At.Items).SelectMany(pair => Enumerable.Range(pair.First + 1, pair.Second - pair.First))];
    }

    // A reading that says the total had fallen leaves open every moment until it, unless the total of the reading before is still there to say when.
    private static IEnumerable<int> SaidToFall(CampaignScreen[] screens)
    {
        int[] readings = [.. Enumerable.Range(0, screens.Length).Where(at => KindOf(screens[at]) == (false, false))];
        var says = Array.FindIndex(readings, at => screens[at].At.SaysFell);
        return says < 0 || (says > 0 && TellsTheTotal(screens[readings[says - 1]])) ? [] : Enumerable.Range(0, readings[says] + 1);
    }

    /// <summary>The small groups some counts give back, each by its ways, the ways left open and whether a count is left that no group explains. No item went the ways of a group of none.</summary>
    private Weighing Weigh(double[][] rows)
    {
        var open = rows is [] ? [] : Enumerable.Range(0, rows[0].Length - 1).ToArray();
        while (open.Length > 0)
        {
            var (basis, left) = Reduced([.. rows.Select(row => (double[])[.. open.Select(way => row[way]), row[^1]])]);
            var groups = Groups(basis);
            var empty = groups.FindAll(group => IsZero(group[^1]));
            if (empty.Count == 0 || left.Any(IsSmall))
            {
                return new Weighing(groups.ConvertAll(group => open.Where((_, column) => !IsZero(group[column])).ToArray()), open, left.Any(IsSmall));
            }

            open = [.. open.Where((_, column) => empty.TrueForAll(group => IsZero(group[column])))];
        }

        return new Weighing([], open, LeavesSmall: false);
    }

    private static bool IsZero(double value) => Math.Abs(value) < Close;

    private bool IsSmall(double value) => !IsZero(value) && Math.Abs(value) < Limit - Close;

    private static ToldCampaign MomentOf(CampaignScreen screen) => screen.At with { Told = CampaignNumbers.None, Open = 0, Resolved = 0, LeftOut = 0, Highest = 0, Fallen = false, LeavesChosenOut = false };

    /// <summary>The rows reduced to one leading column each, and the counts left by the ones the rows before them already gave: the order of the ways changes neither.</summary>
    private static (double[][] Basis, double[] Left) Reduced(double[][] rows)
    {
        List<(double[] Row, int Lead)> basis = [];
        List<double> left = [];
        foreach (var row in rows)
        {
            double[] rest = [.. row];
            basis.ForEach(one => Subtract(rest, one.Row, rest[one.Lead]));
            var lead = Enumerable.Range(0, rest.Length - 1).MaxBy(column => Math.Abs(rest[column]));
            if (IsZero(rest[lead]))
            {
                left.Add(rest[^1]);
                continue;
            }

            rest = [.. rest.Select(value => value / rest[lead])];
            basis.ForEach(one => Subtract(one.Row, rest, one.Row[lead]));
            basis.Add((rest, lead));
        }

        return ([.. basis.Select(one => one.Row)], [.. left]);
    }

    private static void Subtract(double[] row, double[] other, double times)
    {
        for (var column = 0; column < row.Length; column++)
        {
            row[column] -= times * other[column];
        }
    }

    /// <summary>
    /// Every sum of the rows, each taken once or not at all, that counts each way once or not at all and comes to less than the limit: since each row leads a column of its own, no other sum does.
    /// </summary>
    private List<double[]> Groups(double[][] basis)
    {
        if (basis is [])
        {
            return [];
        }

        // The largest counts first: what is left soon is too little to bring a sum back below the limit.
        basis = [.. basis.OrderByDescending(row => Math.Abs(row[^1]))];

        // By each row, the columns no row after it changes any more.
        var settled = Enumerable.Range(0, basis[0].Length - 1).ToLookup(column => Array.FindLastIndex(basis, row => !IsZero(row[column])));
        // The least and the most the count may still change by from each row on.
        double[] least = [.. Enumerable.Range(0, basis.Length + 1).Select(row => basis[row..].Sum(left => Math.Min(left[^1], 0)))];
        double[] most = [.. Enumerable.Range(0, basis.Length + 1).Select(row => basis[row..].Sum(left => Math.Max(left[^1], 0)))];
        List<double[]> groups = [];
        Take(0, new double[basis[0].Length]);
        return groups;

        void Take(int row, double[] sum)
        {
            if (sum[^1] + least[row] >= Limit - Close || sum[^1] + most[row] <= -Close)
            {
                return;
            }

            if (row == basis.Length)
            {
                if (sum[..^1].Any(value => !IsZero(value)))
                {
                    groups.Add(sum);
                }

                return;
            }

            double[] taken = [.. sum];
            Subtract(taken, basis[row], -1);
            foreach (var next in new[] { sum, taken }.Where(next => settled[row].All(column => IsZero(next[column]) || IsZero(next[column] - 1))))
            {
                Take(row + 1, next);
            }
        }
    }

    private sealed record Weighing(List<int[]> Groups, int[] Open, bool LeavesSmall);
}
