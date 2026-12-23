namespace Core.Tests.Properties.Measuring;

/// <summary>The groups whose count some numbers give back with nothing else, however many of them are put together: every set of the ways an item may go that is a combination of theirs.</summary>
internal static class AgreementAlone
{
    private const double Close = 1e-6;

    /// <summary>One row for each group: one for each way of its items and zero for the others.</summary>
    /// <param name="numbers">One row for each number: one for each way of the items it counts and zero for the others.</param>
    /// <param name="ways">How many ways there are.</param>
    internal static IReadOnlyList<int[]> GroupsOf(IReadOnlyList<int[]> numbers, int ways)
    {
        // Each row of the basis leads a column no other has, so a group takes each row once or not at all.
        List<double[]> groups = [new double[ways]];
        foreach (var row in BasisOf(numbers))
        {
            groups.AddRange([.. groups.Select(group => group.Zip(row, (one, other) => one + other).ToArray())]);
        }

        return [.. groups.Where(group => group.All(value => Math.Abs(value) < Close || Math.Abs(value - 1) < Close)).Select(group => group.Select(value => (int)Math.Round(value)).ToArray())];
    }

    private static List<double[]> BasisOf(IReadOnlyList<int[]> numbers)
    {
        List<double[]> basis = [];
        List<int> leads = [];
        foreach (var number in numbers)
        {
            var left = basis.Zip(leads).Aggregate(number.Select(value => (double)value).ToArray(), (rest, one) => Without(rest, one.First, one.Second));
            var lead = Array.FindIndex(left, value => Math.Abs(value) > Close);
            if (lead < 0)
            {
                continue;
            }

            var unit = left.Select(value => value / left[lead]).ToArray();
            basis = [.. basis.Select(row => Without(row, unit, lead)), unit];
            leads.Add(lead);
        }

        return basis;
    }

    private static double[] Without(double[] row, double[] unit, int lead) => [.. row.Zip(unit, (value, one) => value - (row[lead] * one))];
}
