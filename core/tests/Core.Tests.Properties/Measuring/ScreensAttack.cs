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
        double[] moments = [.. numbers.Select(number => number.Moment).Distinct().Order()];
        var ways = Standing.Ways(moments.Length, everyoneTwice);
        int[][] counted =
        [
            .. ways.Select(way => numbers.Select(number => number.Counts(way[Array.IndexOf(moments, number.Moment)]) ? 1 : 0).ToArray()).DistinctBy(string.Concat),
        ];
        List<(int Index, int Item)[]> sums = [];
        Try(new int[numbers.Count], 0, terms, 0);
        int[] weighed = [.. numbers.Index().Where(number => number.Item.Weighed).Select(number => number.Index)];
        var open = Open(sums);
        var alone = Open([.. sums.Where(sum => sum.All(term => numbers[term.Index].Weighed))]);
        int[] agreed = [.. alone.Order()];
        var known = AgreementAlone.GroupsOf([.. weighed.Select(number => agreed.Select(way => counted[way][number]).ToArray())], agreed.Length)
            .Select(group => Key(agreed.Where((way, column) => group[column] == 1 && open.Contains(way))))
            .ToHashSet();
        known.UnionWith(Settled());
        return [.. sums.Where(sum => Told(sum) > 0 && IsGroup(sum, open) && !known.Contains(Key(Members(sum, open)))).Select(Said)];

        IEnumerable<string> Settled()
        {
            (int Index, int Item)[][] settled = [.. sums.Where(sum => sum.All(term => numbers[term.Index].Settled))];
            var left = Open(settled);
            return settled.Where(sum => IsGroup(sum, left)).Select(sum => Key(Members(sum, left).Where(open.Contains)));
        }

        // A group of none leaves its ways out, and with fewer ways other sums become groups.
        HashSet<int> Open(IReadOnlyList<(int Index, int Item)[]> told)
        {
            var left = Enumerable.Range(0, counted.Length).ToHashSet();
            while (told.Where(sum => Told(sum) == 0 && IsGroup(sum, left)).SelectMany(sum => Members(sum, left)).ToArray() is { Length: > 0 } nobody)
            {
                left.ExceptWith(nobody);
            }

            return left;
        }

        void Try(int[] signs, int from, int left, long told)
        {
            if (left < terms && told >= 0 && told < limit)
            {
                sums.Add([.. signs.Index().Where(term => term.Item != 0)]);
            }

            for (var next = from; left > 0 && next < numbers.Count; next++)
            {
                foreach (var sign in new[] { 1, -1 })
                {
                    signs[next] = sign;
                    Try(signs, next + 1, left - 1, told + (sign * numbers[next].Told));
                }

                signs[next] = 0;
            }
        }

        long Told((int Index, int Item)[] sum) => sum.Sum(term => term.Item * numbers[term.Index].Told);
        int Times((int Index, int Item)[] sum, int way) => sum.Sum(term => term.Item * counted[way][term.Index]);
        bool IsGroup((int Index, int Item)[] sum, HashSet<int> among) => among.All(way => Times(sum, way) is 0 or 1);
        int[] Members((int Index, int Item)[] sum, HashSet<int> among) => [.. among.Where(way => Times(sum, way) == 1)];
        string Key(IEnumerable<int> group) => string.Join(',', group.Order());
        string Said((int Index, int Item)[] sum) => string.Join(' ', sum.Select(term => $"{(term.Item > 0 ? '+' : '-')} {numbers[term.Index].Told} {numbers[term.Index].Name} at {numbers[term.Index].Moment:F3}")) + $" = {Told(sum)}";
    }
}
