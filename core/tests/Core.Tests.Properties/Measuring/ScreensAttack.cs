using System.Numerics;
using System.Runtime.InteropServices;

namespace Core.Tests.Properties.Measuring;

/// <summary>A number a screen tells: at which moment, which items it counts, how many there are, and whether it is of the agreement, whose measurements in a row are weighed among themselves.</summary>
internal sealed record ToldNumber(string Name, double Moment, Func<Standing, bool> Counts, long Told, bool Weighed)
{
    /// <summary>The name of the items emptied, were a screen to tell them.</summary>
    internal const string Emptied = "opinion emptied";

    /// <summary>Whether what it gives back together with others of these is no longer looked for.</summary>
    internal bool Settled { get; init; }

    /// <summary>Whether a screen before the one last seen told it, be it of the same moment.</summary>
    internal bool ToldBefore { get; init; }

    /// <summary>Whether it is the zero a yes of the opinion says.</summary>
    internal bool IsYes { get; init; }

    /// <summary>Whether it is the total of the campaign.</summary>
    internal bool IsTotal => Name is "items";

    /// <summary>Whether it says that some items were emptied up to its moment.</summary>
    internal bool TellsEmptied => Name is Emptied && Told > 0;

    /// <summary>Whether its screen says that the total had already been larger.</summary>
    internal bool AfterFall { get; init; }

    /// <summary>The screen that tells it.</summary>
    internal Visited Screen => Name switch
    {
        "measured" or "diverged" or "of one reading" or "undecided" or "repeated" => Visited.Agreement,
        _ when Name.StartsWith("opinion", StringComparison.Ordinal) => Visited.Opinion,
        _ => Visited.Progress,
    };
}

/// <summary>A sum or difference that gives a small group back, how many items it gives, how many of them are not of a group within it that is no longer looked for, and whether the group only takes in, or is within, one of as many items that is no longer looked for, without telling that they are all open: then it says no more than that nobody else is in it.</summary>
internal sealed record GivenBack(string Said, long Told, long New, bool StillTheSameFew)
{
    /// <summary>The numbers it takes, and whether it adds or subtracts each.</summary>
    internal IReadOnlyList<(ToldNumber Number, int Item)> Terms { get; init; } = [];

    /// <summary>Whether the sum counts each item of the campaign once or not at all: a measurement still counts the items emptied before it, and who does not know of them takes the sum for a group it is not.</summary>
    internal bool IsTrueOf(DrawnCampaign campaign) => campaign.Items.All(item => TimesOf(item) is 0 or 1);

    /// <summary>How many times the sum counts an item.</summary>
    internal int TimesOf(DrawnItem item) => Terms.Sum(term => term.Number.Counts(item.At(term.Number.Moment)) ? term.Item : 0);
}

/// <summary>
/// Someone who sees the numbers of the screens and tries every sum and difference of a few of them. The one worth something counts, whichever way each item went, each one once or not at all, and comes to
/// one item or more and fewer than the limit.
/// </summary>
internal static class ScreensAttack
{
    /// <summary>Whether a sum or difference gives back a small group that is true of the campaign. It stops at the first one, since a leak may come in tens of thousands of sums.</summary>
    internal static bool Gives(IReadOnlyList<ToldNumber> numbers, DrawnCampaign campaign, int limit, int terms) => Each(numbers, campaign.EveryoneTwice, limit, terms).Any(one => one.IsTrueOf(campaign));

    /// <summary>The sums and differences that give a small group back, except a group the agreement gives back alone, which the measurements in a row weigh among themselves.</summary>
    /// <param name="numbers">What the screens tell.</param>
    /// <param name="everyoneTwice">Whether every item of the campaign is of two people.</param>
    /// <param name="limit">The limit of the small slice.</param>
    /// <param name="terms">How many numbers a sum takes at most.</param>
    internal static IReadOnlyList<GivenBack> Of(IReadOnlyList<ToldNumber> numbers, bool everyoneTwice, int limit, int terms) => [.. Each(numbers, everyoneTwice, limit, terms)];

    private static IEnumerable<GivenBack> Each(IReadOnlyList<ToldNumber> numbers, bool everyoneTwice, int limit, int terms)
    {
        if (numbers is [])
        {
            return [];
        }

        // Each number is a bit of the key of a way.
        ArgumentOutOfRangeException.ThrowIfGreaterThan(numbers.Count, 64);
        numbers = [.. numbers.OrderByDescending(number => number.Told)];
        double[] moments = [.. numbers.Select(number => number.Moment).Distinct().Order()];
        // An item is known to have left by two totals told, the second one lower, and at any moment between them, or by a screen that tells some emptied, and at any moment up to it.
        var totals = numbers.Where(number => number.IsTotal).Select(number => (At: Array.IndexOf(moments, number.Moment), number.Told)).OrderBy(total => total.At).ToArray();
        var falls = totals.Zip(totals.Skip(1)).Where(pair => pair.Second.Told < pair.First.Told).SelectMany(pair => Enumerable.Range(pair.First.At + 1, pair.Second.At - pair.First.At));
        var emptied = numbers.Where(number => number.TellsEmptied).SelectMany(number => Enumerable.Range(0, Array.IndexOf(moments, number.Moment) + 1));
        // Or by the progress that says so, at any moment up to it, unless the total of the reading before is still there to say when.
        var said = numbers.Where(number => number.AfterFall).Select(number => Array.IndexOf(moments, number.Moment)).DefaultIfEmpty(-1).Min();
        var untilSaid = Enumerable.Range(0, Array.Exists(totals, total => total.At < said) ? 0 : said + 1);
        var ways = Standing.Ways(moments.Length, everyoneTwice, [.. falls.Union(emptied).Union(untilSaid).Order()]);
        // Ways no count tells apart are one.
        var alike = ways.Select(way => (Way: way, Counts: numbers.Select(number => number.Counts(way[Array.IndexOf(moments, number.Moment)]) ? 1 : 0).ToArray())).GroupBy(one => one.Counts.Aggregate(0UL, (key, count) => (key << 1) | (uint)count)).ToArray();
        int[][] counted = [.. alike.Select(same => same.First().Counts)];
        Vector<sbyte>[][] columns = [.. numbers.Select((_, number) => Packed(way => counted[way][number] == 1))];
        List<Sum> sums = [];
        var members = new Vector<sbyte>[columns[0].Length];
        List<(int Index, int Item)> taken = [];
        Try(0, 0);
        int[] weighed = [.. numbers.Index().Where(number => number.Item.Weighed).Select(number => number.Index)];
        var open = Open(sums);
        int[] agreed = [.. WaysOf(Open(sums.Where(sum => sum.Terms.All(term => numbers[term.Index].Weighed))))];
        (long Told, HashSet<int> Ways, HashSet<int> Whole)[] settled = [.. Settled()];
        var known = AgreementAlone.GroupsOf([.. weighed.Select(number => agreed.Select(way => counted[way][number]).ToArray())], agreed.Length)
            .Select(group => agreed.Where((_, column) => group[column] == 1).ToHashSet())
            .Concat(settled.Select(group => group.Whole))
            .ToLookup(whole => Key(whole.Where(way => Takes(open, way))));
        return sums.Where(sum => sum.Told > 0).Select(sum => (Sum: sum, Group: Group(sum, open))).Where(sum => sum.Group is not null)
            .Select(sum => (sum.Sum, Group: WaysOf(sum.Group!).ToHashSet())).Where(sum => !IsKnown(sum.Group)).Select(sum => Given(sum.Sum, sum.Group));

        GivenBack Given(Sum sum, HashSet<int> group) =>
            new(Said(sum), sum.Told, sum.Told - settled.Where(one => one.Ways.IsSubsetOf(group)).Select(one => one.Told).DefaultIfEmpty().Max(), IsStill(sum.Told, group)) { Terms = [.. sum.Terms.Select(term => (numbers[term.Index], term.Item))] };

        bool IsStill(long told, HashSet<int> group) =>
            settled.Any(one => one.Told == told && (one.Ways.IsSubsetOf(group) || group.IsSubsetOf(one.Ways)) && !TellsOpen(group, one.Whole));

        bool IsKnown(HashSet<int> group) => known[Key(group)].Any(whole => !TellsOpen(group, whole));

        // That none of a few known divergences was resolved is news.
        bool TellsOpen(HashSet<int> group, HashSet<int> whole) => Enumerable.Range(0, moments.Length).Any(at => AreOpen(group, at) && !AreOpen(whole, at));

        bool AreOpen(HashSet<int> group, int at) => group.All(way => alike[way].All(one => one.Way[at].Open));

        IEnumerable<(long Told, HashSet<int> Ways, HashSet<int> Whole)> Settled()
        {
            Sum[] before = [.. sums.Where(sum => sum.Terms.All(term => numbers[term.Index].Settled))];
            var left = Open(before);
            HashSet<(long, string)> seen = [];
            foreach (var sum in before)
            {
                // Thousands of sums give the same few groups.
                if (Group(sum, left) is { } group && seen.Add((sum.Told, Convert.ToHexString(MemoryMarshal.AsBytes<Vector<sbyte>>(group)))))
                {
                    var whole = WaysOf(group).ToHashSet();
                    yield return (sum.Told, [.. whole.Where(way => Takes(open, way))], whole);
                }
            }
        }

        // A group of none leaves its ways out, and with fewer ways other sums become groups.
        Vector<sbyte>[] Open(IEnumerable<Sum> told)
        {
            Sum[] none = [.. told.Where(sum => sum.Told == 0)];
            var left = Packed(_ => true);
            for (var before = 0; before != WaysOf(left).Count();)
            {
                before = WaysOf(left).Count();
                foreach (var nobody in none.Select(sum => Group(sum, left)).OfType<Vector<sbyte>[]>())
                {
                    left = [.. left.Zip(nobody, Vector.AndNot)];
                }
            }

            return left;
        }

        void Try(int from, long told)
        {
            if (taken.Count > 0 && told >= 0 && told < limit)
            {
                sums.Add(new Sum([.. taken], told));
            }

            // The numbers go from the largest to the smallest: once the ones still to take cannot bring the sum within the limit, no later one does.
            for (var next = from; taken.Count < terms && next < numbers.Count && Math.Max(told - limit + 1, -told) <= (terms - taken.Count) * numbers[next].Told; next++)
            {
                foreach (var sign in new[] { 1, -1 })
                {
                    taken.Add((next, sign));
                    Try(next + 1, told + (sign * numbers[next].Told));
                    taken.RemoveAt(taken.Count - 1);
                }
            }
        }

        // The ways a sum counts once, of the ones left, or none when it counts one of them otherwise than once or not at all. Many ways at a time, since almost no sum is a group.
        Vector<sbyte>[]? Group(Sum sum, Vector<sbyte>[] left)
        {
            for (var at = 0; at < left.Length; at++)
            {
                var times = Vector<sbyte>.Zero;
                foreach (var (index, sign) in sum.Terms)
                {
                    times = sign > 0 ? times + columns[index][at] : times - columns[index][at];
                }

                members[at] = times & left[at];
                if ((times & -left[at] & ~Vector<sbyte>.One) != Vector<sbyte>.Zero)
                {
                    return null;
                }
            }

            return [.. members];
        }

        // One in the place of each way it takes.
        Vector<sbyte>[] Packed(Func<int, bool> takes) =>
            [.. Enumerable.Range(0, counted.Length).Select(way => takes(way) ? (sbyte)1 : (sbyte)0).Chunk(Vector<sbyte>.Count).Select(some => new Vector<sbyte>([.. some, .. new sbyte[Vector<sbyte>.Count - some.Length]]))];

        IEnumerable<int> WaysOf(Vector<sbyte>[] ways) => Enumerable.Range(0, counted.Length).Where(way => Takes(ways, way));
        static bool Takes(Vector<sbyte>[] ways, int way) => ways[way / Vector<sbyte>.Count][way % Vector<sbyte>.Count] != 0;
        static string Key(IEnumerable<int> group) => string.Join(',', group.Order());
        string Said(Sum sum) => string.Join(' ', sum.Terms.Select(term => $"{(term.Item > 0 ? '+' : '-')} {numbers[term.Index].Told} {numbers[term.Index].Name} at {numbers[term.Index].Moment:F3}")) + $" = {sum.Told}";
    }

    /// <summary>Some of the numbers, each added or subtracted, and what they come to.</summary>
    private sealed record Sum((int Index, int Item)[] Terms, long Told);
}
