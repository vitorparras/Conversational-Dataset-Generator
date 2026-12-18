using Core.Agreement;
using CsCheck;

namespace Core.Tests.Properties.Agreement;

/// <summary>Readings of any campaign, for the properties of the measures.</summary>
internal static class SyntheticCampaigns
{
    private static readonly string[] People = ["P1", "P2", "P3"];
    private static readonly string[] Codes = ["a", "b", "c", "d"];

    // Up to eight items read by some of three people, undecided now and then, tied or chosen, with the later items repeating the message of the first ones.
    public static readonly Gen<ItemReading[]> Rows =
        from items in Gen.Int[1, 8]
        from rows in Gen.Select(Gen.Int[0, 5], Gen.Int[0, 15], Gen.Int[0, 3], Gen.Bool).Array[items * People.Length]
        select rows.SelectMany((row, index) => Row(index, row.Item1, row.Item2, row.Item3, row.Item4)).ToArray();

    public static readonly Gen<(ItemReading[] Rows, ItemReading[] Shuffled)> Orders =
        from rows in Rows from shuffled in Gen.Shuffle(rows) select (rows, shuffled);

    private static IEnumerable<ItemReading> Row(int index, int presence, int marks, int principal, bool derived)
    {
        if (presence == 0)
        {
            return [];
        }

        var item = (index / People.Length) + 1;
        var categories = Codes.Where((_, code) => (marks & (1 << code)) != 0).ToList();
        return [new ItemReading(item, People[index % People.Length], categories, categories.Count == 0 ? null : categories[principal % categories.Count], derived, item > 5 ? item - 5 : null)];
    }
}
