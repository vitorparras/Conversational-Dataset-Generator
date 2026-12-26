using System.Security.Cryptography;
using System.Text;

namespace Core.Agreement;

/// <summary>
/// Who annotates what in a campaign. Each order is the one of the SHA-256 of the seed, the purpose and the name of the item, joined by a slash, so that any language redoes the draw from the
/// seed and the names; the purposes are <c>pair</c>, and <c>order/</c> and <c>return/</c> followed by the code of the person.
/// </summary>
public static class CampaignDraw
{
    private const string PairPurpose = "pair";
    private const string OrderPurpose = "order/";
    private const string ReturnPurpose = "return/";

    /// <summary>The items of each person, in the order they work in.</summary>
    /// <param name="seed">The seed of the campaign and the names of its items.</param>
    /// <param name="people">The code of each person of the campaign.</param>
    /// <param name="readers">For each item, the people of the campaign who have already read it.</param>
    /// <param name="pairPercent">The percentage of the items two people annotate.</param>
    public static IReadOnlyDictionary<long, IReadOnlyList<long>> Of(
        DrawSeed seed, IReadOnlyDictionary<long, string> people, IReadOnlyDictionary<long, IReadOnlySet<long>> readers, int pairPercent)
    {
        ArgumentNullException.ThrowIfNull(seed);
        ArgumentNullException.ThrowIfNull(people);
        ArgumentNullException.ThrowIfNull(readers);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pairPercent, LargestShare(Pairable(people.Count, readers), readers.Count));
        var pairs = RoundedUp(pairPercent, readers.Count);
        var ordered = Ordered(seed, PairPurpose, readers.Keys);
        var paired = ordered.Where(item => IsPairable(people.Count, readers[item])).Take(pairs).ToHashSet();
        var shares = new DrawShares(people);
        foreach (var item in ordered.Where(paired.Contains))
        {
            shares.GiveToTwo(item, readers[item]);
        }

        // The items fewer people can take go first, and the free ones even the loads out.
        foreach (var item in ordered.Where(item => !paired.Contains(item)).OrderByDescending(item => readers[item].Count))
        {
            shares.GiveToOne(item, readers[item]);
        }

        return people.ToDictionary(person => person.Key, IReadOnlyList<long> (person) => Ordered(seed, OrderPurpose + person.Value, shares.Of(person.Key)));
    }

    /// <summary>
    /// The items that come back to the person, in the order they do. The share is of everything drawn for them; it is taken only from what they had never read and no other item repeats, and with
    /// too few of those, fewer come back.
    /// </summary>
    /// <param name="seed">The seed of the campaign and the names of its items.</param>
    /// <param name="person">The code of the person in the campaign.</param>
    /// <param name="drawn">The items drawn for the person.</param>
    /// <param name="percent">The percentage of their items that comes back.</param>
    public static IReadOnlyList<long> Returning(DrawSeed seed, string person, IReadOnlyCollection<DrawnItem> drawn, int percent)
    {
        ArgumentNullException.ThrowIfNull(seed);
        ArgumentNullException.ThrowIfNull(drawn);
        var eligible = drawn.Where(item => item is { ReadBefore: false, Replicated: false }).Select(item => item.Item);
        return [.. Ordered(seed, ReturnPurpose + person, eligible).Take(RoundedUp(percent, drawn.Count))];
    }

    /// <summary>How many items at least two people of the campaign have not read, the only ones a pair comes from.</summary>
    /// <param name="people">How many people the campaign has.</param>
    /// <param name="readers">For each item, the people of the campaign who have already read it.</param>
    public static int Pairable(int people, IReadOnlyDictionary<long, IReadOnlySet<long>> readers)
    {
        ArgumentNullException.ThrowIfNull(readers);
        return readers.Values.Count(read => IsPairable(people, read));
    }

    /// <summary>The largest whole percentage of all the items that the items a pair comes from can fill.</summary>
    /// <param name="pairable">How many items a pair can come from.</param>
    /// <param name="items">How many items the campaign has.</param>
    public static int LargestShare(int pairable, int items) => items == 0 ? 0 : (int)(100L * pairable / items);

    private static int RoundedUp(int percent, int items) => (int)((((long)percent * items) + 99) / 100);

    private static bool IsPairable(int people, IReadOnlySet<long> read) => people - read.Count >= 2;

    private static List<long> Ordered(DrawSeed seed, string purpose, IEnumerable<long> items) =>
        [.. items.OrderBy(item => Digest($"{seed.Value}/{purpose}/{seed.Names[item]}"), StringComparer.Ordinal)];

    private static string Digest(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}
