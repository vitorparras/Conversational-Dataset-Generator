using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Core.Agreement.Tests;

/// <summary>
/// No small count hidden of a measurement comes back from the numbers told of that one, by any sum or subtraction of them, across all the tables (docs/requisitos/016-metricas-recalculaveis.md). Each kind of item is one
/// unknown and each number told one equation over them; what the equations settle is what leaks. The swaps are left out: the rates and the categories give them back, a limit
/// docs/arquitetura/009-modulo-validacao.md declares, and so are the coefficients beyond chance, which are no sum.
/// </summary>
public sealed class MeasurementLeakTests
{
    private const int Limit = 5;
    private const int Prime = int.MaxValue;
    private static readonly CampaignConventions Conventions = new(ReplicatedCounting.Once, [], SuggestionOffered: false) { Categories = ["a", "b", "c"] };

    [Theory]
    [InlineData(2, true, false)]
    [InlineData(2, true, true)]
    [InlineData(3, true, false)]
    [InlineData(3, false, false)]
    [InlineData(4, false, false)]
    public void NoSmallCountHiddenComesBackFromTheNumbersTold(int people, bool everyoneReadsAll, bool oneCategoryEach)
    {
        var kinds = Kinds(people, everyoneReadsAll);
        List<int> plain = [.. Enumerable.Range(0, kinds.Count).Where(kind => Array.TrueForAll(kinds[kind].Readings, reading => reading.Categories.Count == 1))];
        if (oneCategoryEach)
        {
            kinds = plain.ConvertAll(kind => kinds[kind]);
            plain = [.. Enumerable.Range(0, kinds.Count)];
        }

        // What a person of these worlds used comes back seldom: it takes more of them to see it.
        var worlds = oneCategoryEach ? 1500 : 300;

        // The digests of a counter, so that the worlds are always the same.
        var drawn = 0;
        int Next(int from, int to) => from + (int)(BinaryPrimitives.ReadUInt32LittleEndian(SHA256.HashData(BitConverter.GetBytes(drawn++))) % (uint)(to - from));
        List<string> leaks = [];
        var weighed = 0;
        for (var world = 0; world < worlds; world++)
        {
            var counts = new int[kinds.Count];
            foreach (var _ in Enumerable.Range(0, Next(2, 8)))
            {
                counts[Next(0, 4) == 0 ? Next(0, kinds.Count) : plain[Next(0, plain.Count)]] = Next(0, 2) == 0 ? Next(1, Limit) : Next(Limit, 40);
            }

            var measured = CampaignMeasure.Of([.. counts.SelectMany((count, kind) => Enumerable.Repeat(kinds[kind].Readings, count)).SelectMany((item, number) => item.Select(reading => reading with { Item = number }))], Conventions);
            if (MeasurementDisclosure.Of([measured], Limit) is not { } shown)
            {
                continue;
            }

            var (real, told) = (Counts(measured), Told(shown));
            var small = real.Where(count => count.Value is > 0 and < Limit && !told.ContainsKey(count.Key) && !count.Key.StartsWith("swap", StringComparison.Ordinal)).ToList();
            weighed += small.Count;
            var settled = small.Count == 0 ? null : SettledBy(told, kinds);
            leaks.AddRange(small.Where(count => settled!(count.Key)).Select(count => $"{count.Key} = {count.Value}, of {string.Join(" ", told.Select(one => $"{one.Key}:{one.Value.Items}"))}"));
        }

        Assert.True(weighed > 100, "The worlds drawn hide too little to prove anything.");
        Assert.True(leaks.Count == 0, $"{leaks.Count} of {weighed}{Environment.NewLine}{string.Join(Environment.NewLine, leaks.Take(5))}");
    }

    /// <summary>Whether the numbers told leave one answer only for a count.</summary>
    private static Func<string, bool> SettledBy(Dictionary<string, (int Items, Fraction? Value)> told, IReadOnlyList<Kind> kinds)
    {
        var equations = told.SelectMany(one => new[]
        {
            kinds.Select(kind => (long)kind.Counts.GetValueOrDefault(one.Key)).ToArray(),
            [.. kinds.Select(kind => one.Value.Value is { } value ? Modular(kind.Over.GetValueOrDefault(one.Key, Nothing).Minus(value.Times(kind.Of.GetValueOrDefault(one.Key)))) : 0)],
        });

        // A count told as zero, or a rate told as one, leaves out every kind of item it is made of.
        var present = kinds.Select(kind => told.All(one =>
            (one.Value.Items > 0 || kind.Counts.GetValueOrDefault(one.Key) == 0)
            && (one.Value.Value != Fraction.Of(1, 1) || kind.Over.GetValueOrDefault(one.Key, Nothing) == Fraction.Of(kind.Of.GetValueOrDefault(one.Key), 1)))).ToArray();
        List<(int Lead, long[] Row)> reduced = [];
        foreach (var row in equations.Select(equation => equation.Select((value, index) => present[index] ? value : 0).ToArray()))
        {
            Reduce(row, reduced);
            var lead = Array.FindIndex(row, value => value != 0);
            if (lead >= 0)
            {
                var inverse = Inverse(row[lead]);
                reduced.Add((lead, [.. row.Select(value => value * inverse % Prime)]));
            }
        }

        return count =>
        {
            var target = kinds.Select((kind, index) => present[index] ? (long)kind.Counts.GetValueOrDefault(count) : 0).ToArray();
            Reduce(target, reduced);
            return Array.TrueForAll(target, value => value == 0);
        };
    }

    private static void Reduce(long[] row, List<(int Lead, long[] Row)> reduced)
    {
        foreach (var (lead, other) in reduced)
        {
            var factor = row[lead];
            for (var index = 0; factor != 0 && index < row.Length; index++)
            {
                row[index] = (row[index] + ((Prime - factor) * other[index])) % Prime;
            }
        }
    }

    private static long Modular(Fraction value) => (long)(((value.Numerator % Prime) + Prime) % Prime) * Inverse((long)(value.Denominator % Prime)) % Prime;

    private static long Inverse(long value) => (long)System.Numerics.BigInteger.ModPow(value, Prime - 2, Prime);

    private static Fraction Nothing => Fraction.Of(0, 1);

    /// <summary>The numbers the screen tells, under the names of <see cref="Counts" />; the swaps it does not list are none when it says it hides none.</summary>
    private static Dictionary<string, (int Items, Fraction? Value)> Told(ShownMeasurement shown)
    {
        Dictionary<string, (int Items, Fraction? Value)> told = [];
        Tell("total", shown.Total);
        Tell("partial", shown.Partial);
        Tell("principal", shown.Principal);
        Tell("tied", shown.ChosenAgainstTied);
        Rows("category", shown.Categories);
        Rows("pair", shown.Pairs);
        Rows("use", shown.Uses);
        Rows("swap", shown.Swaps);
        foreach (var swap in shown.HidesSwaps ? [] : new[] { "swap a b", "swap a c", "swap b c" })
        {
            told.TryAdd(swap, (0, null));
        }

        return told;

        void Rows(string table, IReadOnlyList<ShownRow> rows)
        {
            foreach (var row in rows)
            {
                Tell($"{table} {string.Join(' ', row.Codes)}", row.Result);
            }
        }

        void Tell(string name, ShownResult result)
        {
            if (result.Items is { } items)
            {
                told[name] = (items, result.Value);
            }
        }
    }

    private static Dictionary<string, int> Counts(CampaignMeasurement measured) =>
        Parts(measured).ToDictionary(part => part.Name, part => part.Items);

    /// <summary>Every number a measurement has, with what its rate is over and of.</summary>
    private static IEnumerable<(string Name, int Items, Fraction Over, int Of)> Parts(CampaignMeasurement measured)
    {
        var observed = measured.All.Observed;
        yield return ("total", observed.Total.Items, observed.Total.Credit, observed.Total.Items);
        yield return ("partial", observed.Partial.Items, observed.Partial.Credit, observed.Partial.Items);
        yield return ("principal", observed.Principal.Observed.Items, observed.Principal.Observed.Credit, observed.Principal.Observed.Items);
        yield return ("tied", observed.Principal.ChosenAgainstTied, Nothing, 0);
        foreach (var category in measured.Diagnosis!.Categories)
        {
            yield return ($"category {category.Category}", category.Items, category.Followed, category.Uses);
        }

        foreach (var pair in measured.All.Kappa)
        {
            yield return ($"pair {pair.First.Person} {pair.Second.Person}", pair.Observed.Items, pair.Observed.Credit, pair.Observed.Items);
        }

        foreach (var (person, use) in measured.Diagnosis.People.SelectMany(person => person.Categories.Select(use => (person.Person, use))))
        {
            yield return ($"use {person} {use.Category}", use.Items, use.Followed, use.Uses);
        }

        foreach (var swap in measured.Diagnosis.Swaps)
        {
            yield return ($"swap {swap.First} {swap.Second}", swap.Items, Nothing, 0);
        }
    }

    /// <summary>Every kind of item there can be: who read it and what each gave it, one category, two with the principal chosen or two of a tie.</summary>
    private static List<Kind> Kinds(int people, bool everyoneReadsAll)
    {
        string[] codes = [.. Enumerable.Range(1, people).Select(person => $"P{person}")];
        string[][] readers = everyoneReadsAll ? [codes] : [.. codes.SelectMany((one, index) => codes[(index + 1)..].Select(other => new[] { one, other }))];
        string[][] two = [["a", "b"], ["b", "a"], ["a", "c"], ["c", "a"], ["b", "c"], ["c", "b"]];
        (string[] Categories, bool Tied)[] given = [(["a"], false), (["b"], false), (["c"], false), .. two.Select(categories => (categories, false)), (two[0], true), (two[2], true), (two[4], true)];
        return
        [
            .. readers.SelectMany(group => group.Aggregate(
                    new List<ItemReading[]> { Array.Empty<ItemReading>() },
                    (items, person) => [.. items.SelectMany(item => given.Select(one => item.Append(Readings.Of(0, person, one.Categories) with { PrincipalDerived = one.Tied }).ToArray()))]))
                .Select(item => new Kind(item, [.. Parts(CampaignMeasure.Of(item, Conventions))])),
        ];
    }

    private sealed class Kind(ItemReading[] readings, IReadOnlyList<(string Name, int Items, Fraction Over, int Of)> parts)
    {
        public ItemReading[] Readings { get; } = readings;

        public Dictionary<string, int> Counts { get; } = parts.ToDictionary(part => part.Name, part => part.Items);

        public Dictionary<string, Fraction> Over { get; } = parts.ToDictionary(part => part.Name, part => part.Over);

        public Dictionary<string, int> Of { get; } = parts.ToDictionary(part => part.Name, part => part.Of);
    }
}
