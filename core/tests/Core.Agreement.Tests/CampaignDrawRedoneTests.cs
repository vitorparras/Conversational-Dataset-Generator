using System.Globalization;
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
    public void DivisionIsRedoneByWhatTheDocumentSays(int people, int[] readBy, int percent) =>
        AssertRedone(people, readBy, percent, item => item.ToString(CultureInfo.InvariantCulture));

    [Theory]
    [MemberData(nameof(Campaigns))]
    public void DrawIsRedoneFromTheCodes(int people, int[] readBy, int percent) => AssertRedone(people, readBy, percent, CodeOf);

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    [InlineData(100)]
    public void WhatComesBackIsRedoneFromTheCodes(int percent)
    {
        var names = Enumerable.Range(1, Items).ToDictionary(item => (long)item, item => CodeOf(item));
        DrawnItem[] drawn = [.. names.Keys.Select(item => new DrawnItem(item, ReadBefore: item % 5 == 0, Replicated: item % 7 == 0))];
        var seed = Digest("zqx-semente");

        var returning = CampaignDraw.Returning(new DrawSeed(seed, names), "BBB-222", drawn, percent);

        var free = names.Keys.Where(item => item % 5 != 0 && item % 7 != 0);
        Assert.Equal(InOrder((seed, names), "return/BBB-222", free).Take((int)Math.Ceiling(percent * Items / 100m)), returning);
    }

    /// <summary>A code of the form the database draws, in an order that says nothing of the number.</summary>
    private static string CodeOf(long item) => string.Concat(SHA256.HashData(Encoding.UTF8.GetBytes($"zqx-item-{item}")).Take(16).Select(drawn => "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"[drawn % 32]));

    private static void AssertRedone(int people, int[] readBy, int percent, Func<long, string> nameOf)
    {
        var names = Enumerable.Range(1, Items).ToDictionary(item => (long)item, item => nameOf(item));

        // Each item read starts at another person, so that who has read is not always the same.
        var readers = Enumerable.Range(1, Items).ToDictionary(
            item => (long)item, IReadOnlySet<long> (item) => Enumerable.Range(0, item <= readBy.Length ? readBy[item - 1] : 0).Select(step => (long)((item + step) % people) + 1).ToHashSet());
        var codes = Enumerable.Range(1, people).ToDictionary(person => (long)person, person => Codes[person - 1]);

        foreach (var seed in Enumerable.Range(0, 5).Select(turn => Digest($"zqx-semente-{turn}")))
        {
            var drawn = CampaignDraw.Of(new DrawSeed(seed, names), codes, readers, percent);

            var byCode = codes.ToDictionary(person => person.Value, person => string.Join(' ', drawn[person.Key]));
            var expected = Redone((seed, names), codes, readers, percent).ToDictionary(person => person.Key, person => string.Join(' ', person.Value));
            Assert.Equal(expected.OrderBy(person => person.Key, StringComparer.Ordinal), byCode.OrderBy(person => person.Key, StringComparer.Ordinal));
        }
    }

    /// <summary>The list of each code, by the paragraphs of the document, in their order.</summary>
    private static Dictionary<string, List<long>> Redone((string Seed, Dictionary<long, string> Names) of, Dictionary<long, string> codes, Dictionary<long, IReadOnlySet<long>> readers, int percent)
    {
        var lists = codes.Values.ToDictionary(code => code, _ => new List<long>());
        var together = new Dictionary<string, int>();
        var inOrder = InOrder(of, "pair", readers.Keys);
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
            // On a tie, the first of them in the order of the codes, which is the order they are listed in.
            var able = Unread(item);
            var (one, other) = able.SelectMany(first => able.Where(code => string.CompareOrdinal(code, first) > 0), (first, second) => (First: first, Second: second))
                .MinBy(pair => Weight(pair.First, pair.Second));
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

        return lists.ToDictionary(list => list.Key, list => InOrder(of, $"order/{list.Key}", list.Value));

        List<string> Unread(long item) => [.. codes.Where(person => !readers[item].Contains(person.Key)).Select(person => person.Value).Order(StringComparer.Ordinal)];

        (int Load, int Together) Weight(string first, string second) => (lists[first].Count + lists[second].Count, together.GetValueOrDefault(first + second));
    }

    private static List<long> InOrder((string Seed, Dictionary<long, string> Names) of, string use, IEnumerable<long> items) =>
        [.. items.OrderBy(item => Digest($"{of.Seed}/{use}/{of.Names[item]}"), StringComparer.Ordinal)];

    private static string Digest(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}
