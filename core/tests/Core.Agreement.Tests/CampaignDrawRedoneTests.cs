using System.Security.Cryptography;
using System.Text;

namespace Core.Agreement.Tests;

/// <summary>
/// Who annotates what, redone outside the draw by what docs/arquitetura/008-modulo-anotacao.md says alone: nothing here calls the draw to know what to expect, so a rule missing from the text
/// is a division that does not match.
/// </summary>
public sealed class CampaignDrawRedoneTests
{
    private const int Items = 23;

    // Out of the order of the numbers of the people, which decides nothing.
    private static readonly string[] Codes = ["CCC-333", "BBB-222", "AAA-444", "DDD-111"];

    /// <summary>How many people of the campaign, how many people have read each of the first items, and the share of the items two people annotate.</summary>
    public static TheoryData<int, int[], int> Campaigns => new()
    {
        { 2, [], 0 },
        { 2, [], 34 },
        { 2, [], 100 },
        { 2, [1, 1, 2, 1, 2], 60 },
        { 3, [], 0 },
        { 3, [], 25 },
        { 3, [], 100 },
        { 3, [1, 1, 1, 1, 1, 1], 100 },
        { 3, [3, 2, 1, 1, 2, 3, 1, 2], 78 },
        { 4, [], 30 },
        { 4, [], 100 },
        { 4, [4, 3, 2, 1, 1, 2, 3, 4, 2, 1], 0 },
        { 4, [4, 3, 2, 1, 1, 2, 3, 4, 2, 1], 40 },
        { 4, [4, 3, 2, 1, 1, 2, 3, 4, 2, 1], 82 },
    };

    [Theory]
    [MemberData(nameof(Campaigns))]
    public void DivisionIsRedoneByWhatTheDocumentSays(int people, int[] readBy, int percent)
    {
        // Each item read starts at another person, so that who has read is not always the same.
        var readers = Enumerable.Range(1, Items).ToDictionary(
            item => (long)item, IReadOnlySet<long> (item) => Enumerable.Range(0, item <= readBy.Length ? readBy[item - 1] : 0).Select(step => (long)((item + step) % people) + 1).ToHashSet());
        var codes = Enumerable.Range(1, people).ToDictionary(person => (long)person, person => Codes[person - 1]);

        foreach (var seed in Enumerable.Range(0, 5).Select(turn => Digest($"zqx-semente-{turn}")))
        {
            var drawn = CampaignDraw.Of(seed, codes, readers, percent);

            var byCode = codes.ToDictionary(person => person.Value, person => string.Join(' ', drawn[person.Key]));
            var expected = Redone(seed, codes, readers, percent).ToDictionary(person => person.Key, person => string.Join(' ', person.Value));
            Assert.Equal(expected.OrderBy(person => person.Key, StringComparer.Ordinal), byCode.OrderBy(person => person.Key, StringComparer.Ordinal));
        }
    }

    /// <summary>The list of each code, by the paragraphs of the document, in their order.</summary>
    private static Dictionary<string, List<long>> Redone(string seed, Dictionary<long, string> codes, Dictionary<long, IReadOnlySet<long>> readers, int percent)
    {
        var lists = codes.Values.ToDictionary(code => code, _ => new List<long>());
        var together = new Dictionary<string, int>();
        var inOrder = InOrder(seed, "pair", readers.Keys);
        var toPair = Math.Ceiling(percent * readers.Count / 100m);
        var pairs = new List<long>();
        foreach (var item in inOrder)
        {
            if (pairs.Count < toPair && Unread(item).Count >= 2)
            {
                pairs.Add(item);
            }
        }

        foreach (var item in pairs)
        {
            (string First, string Second)? chosen = null;
            foreach (var first in Unread(item))
            {
                foreach (var second in Unread(item).Where(code => string.CompareOrdinal(code, first) > 0))
                {
                    if (chosen is not { } best || Weight(first, second).CompareTo(Weight(best.First, best.Second)) < 0)
                    {
                        chosen = (first, second);
                    }
                }
            }

            var (one, other) = chosen!.Value;
            together[one + other] = together.GetValueOrDefault(one + other) + 1;
            lists[one].Add(item);
            lists[other].Add(item);
        }

        for (var read = codes.Count; read >= 0; read--)
        {
            foreach (var item in inOrder.Where(item => !pairs.Contains(item) && readers[item].Count == read))
            {
                var able = read == codes.Count ? [.. codes.Values.Order(StringComparer.Ordinal)] : Unread(item);
                lists[able.First(code => lists[code].Count == able.Min(each => lists[each].Count))].Add(item);
            }
        }

        return lists.ToDictionary(list => list.Key, list => InOrder(seed, $"order/{list.Key}", list.Value));

        List<string> Unread(long item) => [.. codes.Where(person => !readers[item].Contains(person.Key)).Select(person => person.Value).Order(StringComparer.Ordinal)];

        (int Load, int Together) Weight(string first, string second) => (lists[first].Count + lists[second].Count, together.GetValueOrDefault(first + second));
    }

    private static List<long> InOrder(string seed, string use, IEnumerable<long> items) => [.. items.OrderBy(item => Digest($"{seed}/{use}/{item}"), StringComparer.Ordinal)];

    private static string Digest(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}
