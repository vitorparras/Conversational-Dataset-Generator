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
        var alone = Open([.. sums.Where(sum => sum.All(term => numbers[term.Index].Weighed))]);
        int[] agreed = [.. alone.Order()];
        var known = AgreementAlone.GroupsOf([.. weighed.Select(number => agreed.Select(way => counted[way][number]).ToArray())], agreed.Length)
            .Select(group => Key(agreed.Where((way, column) => group[column] == 1 && open.Contains(way))))
            .ToHashSet();
        known.UnionWith(Settled());
        return [.. Groups(sums.Where(sum => Told(sum) > 0), open).Where(group => !known.Contains(Key(group.Members))).Select(group => Said(group.Sum))];

        IEnumerable<string> Settled()
        {
            (int Index, int Item)[][] settled = [.. sums.Where(sum => sum.All(term => numbers[term.Index].Settled))];
            return Groups(settled, Open(settled)).Select(group => Key(group.Members.Where(open.Contains)));
        }

        // A group of none leaves its ways out, and with fewer ways other sums become groups.
        HashSet<int> Open(IReadOnlyList<(int Index, int Item)[]> told)
        {
            var left = Enumerable.Range(0, counted.Length).ToHashSet();
            while (Groups(told.Where(sum => Told(sum) == 0), left).SelectMany(group => group.Members).ToArray() is { Length: > 0 } nobody)
            {
                left.ExceptWith(nobody);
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

        // Many ways at a time, since almost no sum is a group.
        IEnumerable<((int Index, int Item)[] Sum, int[] Members)> Groups(IEnumerable<(int Index, int Item)[]> told, HashSet<int> among)
        {
            var left = Packed(among.Contains);
            return told.Where(sum => IsGroup(sum, left)).Select(sum => (sum, among.Where(way => sum.Sum(term => term.Item * counted[way][term.Index]) == 1).ToArray()));
        }

        bool IsGroup((int Index, int Item)[] sum, Vector<sbyte>[] left)
        {
            for (var at = 0; at < left.Length; at++)
            {
                var times = Vector<sbyte>.Zero;
                foreach (var (index, sign) in sum)
                {
                    times = sign > 0 ? times + columns[index][at] : times - columns[index][at];
                }

                if ((times & -left[at] & ~Vector<sbyte>.One) != Vector<sbyte>.Zero)
                {
                    return false;
                }
            }

            return true;
        }

        // One in the place of each way it takes.
        Vector<sbyte>[] Packed(Func<int, bool> takes) =>
            [.. Enumerable.Range(0, counted.Length).Select(way => takes(way) ? (sbyte)1 : (sbyte)0).Chunk(Vector<sbyte>.Count).Select(some => new Vector<sbyte>([.. some, .. new sbyte[Vector<sbyte>.Count - some.Length]]))];

        long Told((int Index, int Item)[] sum) => sum.Sum(term => term.Item * numbers[term.Index].Told);
        string Key(IEnumerable<int> group) => string.Join(',', group.Order());
        string Said((int Index, int Item)[] sum) => string.Join(' ', sum.Select(term => $"{(term.Item > 0 ? '+' : '-')} {numbers[term.Index].Told} {numbers[term.Index].Name} at {numbers[term.Index].Moment:F3}")) + $" = {Told(sum)}";
    }
}
