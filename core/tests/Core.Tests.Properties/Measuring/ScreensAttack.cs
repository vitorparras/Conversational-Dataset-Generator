using System.Numerics;

namespace Core.Tests.Properties.Measuring;

/// <summary>A number a screen tells: at which moment, which items it counts, how many there are, and whether it is of the agreement or the total of the campaign.</summary>
internal sealed record ToldNumber(string Name, double Moment, Func<Standing, bool> Counts, long Told, bool Weighed)
{
    /// <summary>Whether what it gives back together with others of these is no longer looked for.</summary>
    internal bool Settled { get; init; }

    /// <summary>Whether it is the zero a yes of the opinion says.</summary>
    internal bool IsYes { get; init; }
}

/// <summary>
/// Someone who sees the numbers of the screens and tries every sum and difference of a few of them. The one worth something counts, whichever way each item went, each one once or not at all, and comes to
/// one item or more and fewer than the limit.
/// </summary>
internal static class ScreensAttack
{
    /// <summary>The sums and differences that give a small group back, except a group the agreement gives back alone, which the measurements in a row weigh among themselves.</summary>
    /// <param name="numbers">What the screens tell.</param>
    /// <param name="everyoneTwice">Whether every item of the campaign is of two people.</param>
    /// <param name="limit">The limit of the small slice.</param>
    /// <param name="terms">How many numbers a sum takes at most.</param>
    internal static IReadOnlyList<string> Of(IReadOnlyList<ToldNumber> numbers, bool everyoneTwice, int limit, int terms)
    {
        numbers = [.. numbers.OrderByDescending(number => number.Told)];
        double[] moments = [.. numbers.Select(number => number.Moment).Distinct().Order()];
        var ways = Standing.Ways(moments.Length, everyoneTwice);
        int[][] counted =
        [
            .. ways.Select(way => numbers.Select(number => number.Counts(way[Array.IndexOf(moments, number.Moment)]) ? 1 : 0).ToArray()).DistinctBy(string.Concat),
        ];
        Vector<sbyte>[][] columns = [.. numbers.Select((_, number) => Packed(way => counted[way][number] == 1))];
        List<(int Index, int Item)[]> sums = [];
        List<(int Index, int Item)> taken = [];
        Try(0, 0);
        int[] weighed = [.. numbers.Index().Where(number => number.Item.Weighed).Select(number => number.Index)];
        var open = Open(sums);
        int[] agreed = [.. WaysOf(Open(sums.Where(sum => sum.All(term => numbers[term.Index].Weighed))))];
        var known = AgreementAlone.GroupsOf([.. weighed.Select(number => agreed.Select(way => counted[way][number]).ToArray())], agreed.Length)
            .Select(group => Key(agreed.Where((way, column) => group[column] == 1 && Takes(open, way))))
            .ToHashSet();
        known.UnionWith(Settled());
        return [.. sums.Where(sum => Told(sum) > 0 && Group(sum, open) is { } group && !known.Contains(Key(WaysOf(group)))).Select(Said)];

        IEnumerable<string> Settled()
        {
            (int Index, int Item)[][] settled = [.. sums.Where(sum => sum.All(term => numbers[term.Index].Settled))];
            var left = Open(settled);
            return settled.Select(sum => Group(sum, left)).OfType<Vector<sbyte>[]>().Select(group => Key(WaysOf(group).Where(way => Takes(open, way))));
        }

        // A group of none leaves its ways out, and with fewer ways other sums become groups.
        Vector<sbyte>[] Open(IEnumerable<(int Index, int Item)[]> told)
        {
            (int Index, int Item)[][] none = [.. told.Where(sum => Told(sum) == 0)];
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
                sums.Add([.. taken]);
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
        Vector<sbyte>[]? Group((int Index, int Item)[] sum, Vector<sbyte>[] left)
        {
            var members = new Vector<sbyte>[left.Length];
            for (var at = 0; at < left.Length; at++)
            {
                var times = Vector<sbyte>.Zero;
                foreach (var (index, sign) in sum)
                {
                    times = sign > 0 ? times + columns[index][at] : times - columns[index][at];
                }

                members[at] = times & left[at];
                if ((times & -left[at] & ~Vector<sbyte>.One) != Vector<sbyte>.Zero)
                {
                    return null;
                }
            }

            return members;
        }

        // One in the place of each way it takes.
        Vector<sbyte>[] Packed(Func<int, bool> takes) =>
            [.. Enumerable.Range(0, counted.Length).Select(way => takes(way) ? (sbyte)1 : (sbyte)0).Chunk(Vector<sbyte>.Count).Select(some => new Vector<sbyte>([.. some, .. new sbyte[Vector<sbyte>.Count - some.Length]]))];

        IEnumerable<int> WaysOf(Vector<sbyte>[] ways) => Enumerable.Range(0, counted.Length).Where(way => Takes(ways, way));
        bool Takes(Vector<sbyte>[] ways, int way) => ways[way / Vector<sbyte>.Count][way % Vector<sbyte>.Count] != 0;
        long Told((int Index, int Item)[] sum) => sum.Sum(term => term.Item * numbers[term.Index].Told);
        string Key(IEnumerable<int> group) => string.Join(',', group.Order());
        string Said((int Index, int Item)[] sum) => string.Join(' ', sum.Select(term => $"{(term.Item > 0 ? '+' : '-')} {numbers[term.Index].Told} {numbers[term.Index].Name} at {numbers[term.Index].Moment:F3}")) + $" = {Told(sum)}";
    }
}
