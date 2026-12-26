using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Core.Agreement.Tests;

/// <summary>Who annotates what in a campaign (docs/arquitetura/008-modulo-anotacao.md): the pairs, the share of each person and the order each one works in.</summary>
public sealed class CampaignDrawTests
{
    private const string SeedValue = "00112233445566778899aabbccddeeff00112233445566778899aabbccddeeff";

    // By their numbers, as the campaigns opened before the items had a code.
    private static readonly DrawSeed Seed = new(SeedValue, Enumerable.Range(0, 301).ToDictionary(item => (long)item, item => item.ToString(CultureInfo.InvariantCulture)));
    private static readonly DrawSeed OtherSeed = Seed with { Value = "ff112233445566778899aabbccddeeff00112233445566778899aabbccddeeff" };

    [Fact]
    public void SameSeedGivesTheSameDraw()
    {
        var first = CampaignDraw.Of(Seed, People(3), Unread(40), 25);
        var again = CampaignDraw.Of(Seed, People(3), Unread(40), 25);
        var other = CampaignDraw.Of(OtherSeed, People(3), Unread(40), 25);

        Assert.Equal(first, again);
        Assert.NotEqual(first, other);
    }

    [Fact]
    public void AnyoneRedoesTheDrawFromTheSeed()
    {
        var drawn = CampaignDraw.Of(Seed, People(3), Unread(40), 25);

        var pairs = Enumerable.Range(1, 40).OrderBy(item => Digest("pair", item), StringComparer.Ordinal).Take(10).Select(item => (long)item).Order();
        Assert.Equal(pairs, Paired(drawn));
        Assert.Equal(drawn[2].OrderBy(item => Digest("order/BBB-222", item), StringComparer.Ordinal), drawn[2]);
    }

    [Theory]
    [InlineData(10, 20, 2)]
    [InlineData(11, 20, 3)]
    [InlineData(101, 1, 2)]
    [InlineData(10, 0, 0)]
    [InlineData(10, 100, 10)]
    public void ShareIsRoundedUp(int items, int percent, int pairs)
    {
        var drawn = CampaignDraw.Of(Seed, People(3), Unread(items), percent);

        Assert.Equal(pairs, Paired(drawn).Count());
    }

    [Theory]
    [InlineData(2, 41, 33)]
    [InlineData(3, 40, 25)]
    [InlineData(4, 43, 50)]
    [InlineData(5, 7, 100)]
    public void NobodyGetsOverOneItemMoreThanAnother(int people, int items, int percent)
    {
        var loads = CampaignDraw.Of(Seed, People(people), Unread(items), percent).Values.Select(own => own.Count).ToList();

        Assert.InRange(loads.Max() - loads.Min(), 0, 1);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public void PairsAlternate(int people)
    {
        var drawn = CampaignDraw.Of(Seed, People(people), Unread(50), 100);

        var together = (from one in drawn.Keys from other in drawn.Keys where one < other select drawn[one].Intersect(drawn[other]).Count()).ToList();
        Assert.InRange(together.Max() - together.Min(), 0, 1);
    }

    [Fact]
    public void EveryItemIsAnnotatedAndNobodyGetsOneTwice()
    {
        var drawn = CampaignDraw.Of(Seed, People(3), Unread(40), 25);

        Assert.Equal(Unread(40).Keys.Order(), drawn.Values.SelectMany(own => own).Distinct().Order());
        Assert.All(drawn.Values, own => Assert.Equal(own.Count, own.Distinct().Count()));
    }

    [Fact]
    public void PairsComeOnlyFromItemsTwoPeopleHaveNotRead()
    {
        var items = Unread(20);
        foreach (var item in Enumerable.Range(1, 8))
        {
            items[item] = new HashSet<long> { 1, 2 };
        }

        items[9] = new HashSet<long> { 1 };

        var drawn = CampaignDraw.Of(Seed, People(3), items, 60);

        Assert.Equal(Enumerable.Range(9, 12).Select(item => (long)item), Paired(drawn));
        Assert.DoesNotContain(9, drawn[1]);
    }

    [Fact]
    public void ItemAlreadyReadGoesOnceAndToWhoHasNotReadIt()
    {
        var items = Unread(6);
        items[1] = new HashSet<long> { 1, 2 };
        items[2] = new HashSet<long> { 1, 2, 3 };

        var drawn = CampaignDraw.Of(Seed, People(3), items, 50);

        Assert.Equal([3], drawn.Where(person => person.Value.Contains(1)).Select(person => person.Key));
        Assert.Single(drawn, person => person.Value.Contains(2));
    }

    [Fact]
    public void PairNeverIncludesWhoHasReadTheItem()
    {
        var drawn = CampaignDraw.Of(Seed, People(3), ReadByTheFirst(20, 10), 100);

        Assert.DoesNotContain(drawn[1], item => item <= 10);
        Assert.Equal(20, Paired(drawn).Count());
    }

    /// <summary>
    /// Who has annotated the item has read it, and the first annotation of who has not is independent (docs/arquitetura/008-modulo-anotacao.md, docs/requisitos/011-anotacoes-independentes.md):
    /// the opinion, the stock and the progress say the same of an item only while no draw gives it to one of each.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void NoItemGoesToOneWhoHasReadItAndOneWhoHasNot(int people)
    {
        // Three items for each group of people who may have read one, from nobody to everybody.
        var groups = 1 << people;
        var readers = Enumerable.Range(0, 3 * groups).ToDictionary(
            item => (long)item, IReadOnlySet<long> (item) => Enumerable.Range(0, people).Where(person => ((item % groups) >> person & 1) == 1).Select(person => person + 1L).ToHashSet());
        var largest = CampaignDraw.LargestShare(CampaignDraw.Pairable(people, readers), readers.Count);

        foreach (var percent in new[] { 0, largest / 2, largest })
        {
            var drawn = CampaignDraw.Of(Seed, People(people), readers, percent);

            Assert.All(readers, item =>
            {
                var given = drawn.Where(person => person.Value.Contains(item.Key)).Select(person => person.Key).ToList();
                Assert.NotEmpty(given);
                Assert.True(!given.Exists(item.Value.Contains) || (given.Count == 1 && item.Value.Count == people), $"{percent}%: {item.Key}");
            });
        }
    }

    [Fact]
    public void FreeItemsEvenOutTheLoadsOfTheOnesAlreadyRead()
    {
        var drawn = CampaignDraw.Of(Seed, People(2), ReadByTheFirst(10, 5), 0);

        Assert.Equal((5, 5), (drawn[1].Count, drawn[2].Count));
    }

    [Fact]
    public void ItemThatCouldGoToAnyoneGoesToTheFirstCode()
    {
        // The two have nothing yet, and "BBB-222" comes before "CCC-333", whatever the number of the person.
        var drawn = CampaignDraw.Of(Seed, People(2), Unread(1), 0);

        Assert.Equal((0, 1), (drawn[1].Count, drawn[2].Count));
    }

    [Fact]
    public void DrawOfNothingGivenIsRefused()
    {
        Assert.Throws<ArgumentNullException>("seed", () => CampaignDraw.Of(null!, People(3), Unread(1), 0));
        Assert.Throws<ArgumentNullException>("seed", () => CampaignDraw.Returning(null!, "BBB-222", Drawn(1), 25));
        Assert.Throws<ArgumentNullException>("drawn", () => CampaignDraw.Returning(Seed, "BBB-222", null!, 25));
        Assert.Throws<ArgumentNullException>("readers", () => CampaignDraw.Pairable(3, null!));
    }

    [Theory]
    [InlineData(3, 7, 42)]
    [InlineData(2, 3, 66)]
    [InlineData(1, 300, 0)]
    public void LargestShareIsRoundedDown(int pairable, int items, int percent) => Assert.Equal(percent, CampaignDraw.LargestShare(pairable, items));

    [Theory]
    [InlineData(7, 3)]
    [InlineData(10, 10)]
    [InlineData(300, 1)]
    [InlineData(5, 0)]
    public void LargestPossibleShareIsTheOneThatOpens(int count, int pairable)
    {
        var items = Unread(count);
        foreach (var item in Enumerable.Range(pairable + 1, count - pairable))
        {
            items[item] = new HashSet<long> { 1, 2 };
        }

        var largest = CampaignDraw.LargestShare(CampaignDraw.Pairable(3, items), count);

        Assert.Equal(pairable, CampaignDraw.Pairable(3, items));
        Assert.InRange(Paired(CampaignDraw.Of(Seed, People(3), items, largest)).Count(), 0, pairable);
        Assert.Throws<ArgumentOutOfRangeException>(() => CampaignDraw.Of(Seed, People(3), items, largest + 1));
    }

    [Fact]
    public void NothingToAnnotateAllowsNoShare() => Assert.Equal(0, CampaignDraw.LargestShare(0, 0));

    [Fact]
    public void AnyoneRedoesTheDrawOfTheReturnFromTheSeed()
    {
        var returning = CampaignDraw.Returning(Seed, "BBB-222", Drawn(40), 25);

        Assert.Equal(Enumerable.Range(1, 40).Select(item => (long)item).OrderBy(item => Digest("return/BBB-222", item), StringComparer.Ordinal).Take(10), returning);
        Assert.NotEqual(CampaignDraw.Returning(Seed, "AAA-444", Drawn(40), 25), returning);
    }

    [Theory]
    [InlineData(10, 20, 2)]
    [InlineData(11, 20, 3)]
    [InlineData(1, 1, 1)]
    [InlineData(10, 0, 0)]
    [InlineData(10, 100, 10)]
    [InlineData(0, 100, 0)]
    public void ShareOfTheReturnIsRoundedUp(int items, int percent, int returning) =>
        Assert.Equal(returning, CampaignDraw.Returning(Seed, "BBB-222", Drawn(items), percent).Count);

    [Fact]
    public void DrawOfTheReturnLeavesReplicatedOut()
    {
        DrawnItem[] drawn = [.. Drawn(10).Select(item => item with { Replicated = item.Item <= 4 })];

        // Half of the ten is taken from the six left, and the whole gives back no more than them.
        Assert.Equal(5, CampaignDraw.Returning(Seed, "BBB-222", drawn, 50).Count);
        Assert.Equal([5, 6, 7, 8, 9, 10], CampaignDraw.Returning(Seed, "BBB-222", drawn, 100).Order());
    }

    [Fact]
    public void DrawOfTheReturnTakesOnlyFirstReadings()
    {
        DrawnItem[] drawn = [.. Drawn(10).Select(item => item with { ReadBefore = item.Item > 7 })];

        Assert.Equal(5, CampaignDraw.Returning(Seed, "BBB-222", drawn, 50).Count);
        Assert.Equal([1, 2, 3, 4, 5, 6, 7], CampaignDraw.Returning(Seed, "BBB-222", drawn, 100).Order());
    }

    private static DrawnItem[] Drawn(int count) => [.. Enumerable.Range(1, count).Select(item => new DrawnItem(item, ReadBefore: false, Replicated: false))];

    private static Dictionary<long, string> People(int count) =>
        new Dictionary<long, string> { [1] = "CCC-333", [2] = "BBB-222", [3] = "AAA-444", [4] = "EEE-555", [5] = "DDD-666" }.Take(count).ToDictionary();

    private static Dictionary<long, IReadOnlySet<long>> Unread(int count) =>
        Enumerable.Range(1, count).ToDictionary(item => (long)item, IReadOnlySet<long> (_) => new HashSet<long>());

    private static Dictionary<long, IReadOnlySet<long>> ReadByTheFirst(int count, int read) =>
        Enumerable.Range(1, count).ToDictionary(item => (long)item, IReadOnlySet<long> (item) => new HashSet<long>(item <= read ? [1] : []));

    private static IEnumerable<long> Paired(IReadOnlyDictionary<long, IReadOnlyList<long>> drawn) =>
        drawn.Values.SelectMany(own => own).CountBy(item => item).Where(times => times.Value == 2).Select(times => times.Key).Order();

    private static string Digest(string purpose, long item) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{SeedValue}/{purpose}/{item}"))));
}
