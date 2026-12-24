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
    private readonly Dictionary<int, IReadOnlyList<ItemStanding[]>> paths = [];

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
    /// Whether a screen, put together with the others, gives back the count of a small group. What the agreement and the total of the campaign give back by themselves is weighed elsewhere, and what the
    /// others already give back no longer depends on the screen: neither is of it.
    /// </summary>
    /// <param name="others">What each screen before it told, the ones of each kind in the order they came.</param>
    /// <param name="screen">What the screen would tell.</param>
    public bool GivenBackBy(IReadOnlyCollection<CampaignScreen> others, CampaignScreen screen)
    {
        ArgumentNullException.ThrowIfNull(others);
        ArgumentNullException.ThrowIfNull(screen);

        // Within a campaign no item comes, and the items decided and the ones read twice only grow: that puts the screens in order.
        CampaignScreen[] ordered = [.. others.Append(screen).OrderByDescending(one => one.At.Items).ThenBy(one => one.At.Decided + one.At.Twice).ThenBy(one => one.At.Waiting)];
        int[] apart = [.. Enumerable.Range(0, ordered.Length)];

        // Two screens of the same counts may be of one moment, or of two with some items gone each way: whoever reads them may take them as either.
        int[] together = [.. apart.Select(at => Array.FindIndex(ordered, one => MomentOf(one) == MomentOf(ordered[at])))];
        return GivenBackBy(ordered, together, screen) || (!together.SequenceEqual(apart) && Orders(ordered, screen).Any(order => GivenBackBy(order, apart, screen)));
    }

    /// <summary>Every order the screens may have come in: what is kept of a measurement does not say when each other screen of its counts told them. The ones of one kind stay as given, and the last one last.</summary>
    private static IEnumerable<CampaignScreen[]> Orders(CampaignScreen[] left, CampaignScreen last) =>
        left is [] ? [[]] : left.TakeWhile(one => MomentOf(one) == MomentOf(left[0])).DistinctBy(KindOf).Where(one => !ReferenceEquals(one, last) || ReferenceEquals(one, left[0]))
            .SelectMany(one => Orders([.. left.Where(other => !ReferenceEquals(other, one))], last).Select(rest => (CampaignScreen[])[one, .. rest]));

    private bool GivenBackBy(CampaignScreen[] screens, int[] moments, CampaignScreen last)
    {
        var numbers = screens.SelectMany((screen, at) => screen.Numbers().Select(number => (Moment: moments[at], number.Counts, number.Told, number.Weighed, Before: !ReferenceEquals(screen, last)))).ToArray();
        if (!paths.TryGetValue(screens.Length, out var every))
        {
            every = ItemStanding.Paths(screens.Length, everyoneTwice);
            paths.Add(screens.Length, every);
        }

        var alike = every.GroupBy(path => string.Concat(numbers.Select(number => number.Counts(path[number.Moment]) ? '1' : '0'))).ToArray();
        double[][] ways = [.. alike.Select(way => way.Key.Select(counted => (double)(counted - '0')).ToArray())];

        // One row for each count told: one or zero for each way an item may go, by whether it is counted, and at the end the count. Ways no count tells apart are one.
        double[][] rows = [.. numbers.Select((number, row) => (double[])[.. ways.Select(way => way[row]), number.Told])];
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
        int[][] given = [.. Weigh([.. rows.Where((_, row) => numbers[row].Weighed)]).Groups, .. before.Groups];
        var known = given.ToLookup(group => KeyOf(group.Intersect(all.Open)));
        if (all.Groups.Exists(group => !known.Contains(KeyOf(group))))
        {
            return true;
        }

        // Nor may the screen say of a group already given back that it is all a count changed by, as the divergences still open, unless that was sure of its items before.
        var now = all.Groups.Select(KeyOf).ToHashSet();
        var said =
            from at in moments.Distinct()
            from other in moments.Distinct()
            from counts in CampaignScreen.Counted
            select (Func<ItemStanding[], bool>)(path => counts(path[at]) && !counts(path[other]));
        return said.Any(counts => Taken(counts) is { } group && now.Contains(group) && !known[group].Any(one => one.Intersect(before.Open).All(way => alike[way].All(counts))));

        // The ways a count takes of the ones left open, or none when the counts told do not tell them from others.
        string? Taken(Func<ItemStanding[], bool> counts) =>
            all.Open.All(way => alike[way].Select(counts).Distinct().Count() == 1) ? KeyOf(all.Open.Where(way => counts(alike[way].First()))) : null;
    }

    private static string KeyOf(IEnumerable<int> group) => string.Join(',', group);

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

    // The agreement measures, and only the opinion tells the counts from the missing on.
    private static (bool Measures, bool Answers) KindOf(CampaignScreen screen) => (screen.Measured is not null, screen.At.Told >= CampaignNumbers.Missing);

    private static ToldCampaign MomentOf(CampaignScreen screen) => screen.At with { Told = CampaignNumbers.None, Open = 0, Resolved = 0, LeftOut = 0 };

    /// <summary>The rows reduced to one leading column each, and the counts left by the ones the others already gave.</summary>
    private static (double[][] Basis, double[] Left) Reduced(double[][] rows)
    {
        double[][] reduced = [.. rows.Select(row => row.ToArray())];
        var done = 0;
        for (var column = 0; reduced.Length > done && column < reduced[0].Length - 1; column++)
        {
            var pivot = Enumerable.Range(done, reduced.Length - done).MaxBy(row => Math.Abs(reduced[row][column]));
            if (IsZero(reduced[pivot][column]))
            {
                continue;
            }

            (reduced[done], reduced[pivot]) = (reduced[pivot], reduced[done]);
            var lead = reduced[done][column];
            reduced[done] = [.. reduced[done].Select(value => value / lead)];
            foreach (var row in Enumerable.Range(0, reduced.Length).Where(row => row != done && !IsZero(reduced[row][column])))
            {
                Subtract(reduced[row], reduced[done], reduced[row][column]);
            }

            done++;
        }

        return (reduced[..done], [.. reduced[done..].Select(row => row[^1])]);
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

        // The columns no row after the one given changes any more.
        var settled = Enumerable.Range(0, basis.Length).Select(row => Enumerable.Range(0, basis[0].Length - 1)
            .Where(column => !IsZero(basis[row][column]) && basis[(row + 1)..].All(later => IsZero(later[column]))).ToArray()).ToArray();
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
