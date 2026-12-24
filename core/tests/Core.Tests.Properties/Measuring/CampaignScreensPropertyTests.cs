using System.Globalization;
using Core.Agreement;
using Core.Tests.Support.Harness;
using CsCheck;

namespace Core.Tests.Properties.Measuring;

/// <summary>What holds between the screens that tell the counts of a campaign: no sum or difference of the numbers of the progress, of the agreement and of the opinion gives back how many items a small group has.</summary>
public sealed class CampaignScreensPropertyTests
{
    private const int Terms = 5;
    private const double Start = 0.25, Before = 0.5, Moment = 1, After = 2;

    [Theory]
    [Trait("Kind", "Property")]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(10)]
    public void NoSumOrDifferenceOfTheScreensGivesASmallGroupBack(int limit) => PropertyRunner.FromProcess().Check(DrawnCampaign.Drawn, campaign => Assert.False(GivenBackByAnswers(campaign, limit, Terms)));

    /// <summary>The opinion never hides an answer, so what a yes gives back with the screens before it is left out.</summary>
    [Theory]
    [Trait("Kind", "Property")]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(10)]
    public void OnlyTheAnswersOfTheOpinionGiveASmallGroupBack(int limit) => PropertyRunner.FromProcess().Check(DrawnCampaign.Judged, campaign => _ = GivenBackByAnswers(campaign, limit, terms: 4, byAYes: false));

    /// <summary>The last measurement of a closed campaign is told however few items it has more: the difference to the one before it is the only group it gives back, and the progress and the opinion weigh it.</summary>
    [Theory]
    [Trait("Kind", "Property")]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(10)]
    public void LastMeasurementOfAClosedCampaignGivesNoOtherSmallGroupBack(int limit)
    {
        var close = 0;
        PropertyRunner.FromProcess().Check(DrawnCampaign.Closing, campaign =>
        {
            _ = GivenBackByAnswers(campaign, limit, terms: 4, byAYes: false);
            long[] measured = [.. new WatchedCampaign(campaign, limit).Visits().Last().Where(number => number.Name == "measured").Select(number => number.Told)];
            _ = measured is [var before, var last] && last > before && last - before < limit ? Interlocked.Increment(ref close) : 0;
        });

        Assert.True(close > 0, "No campaign drawn told a last measurement a few items after the one before it.");
    }

    /// <summary>A campaign drawn once whose measurements told of two divergences more, and whose progress, read again, told that both were still open.</summary>
    [Fact]
    public void ProgressReadAgainForTheOpinionDoesNotSayHowManyDivergencesAreStillOpen() =>
        DrawnCampaign.Closing.Sample(campaign => Assert.False(GivenBackByAnswers(campaign, limit: 3, terms: 4, byAYes: false)), iter: 1, seed: "4in1-zkWr4i6", threads: 1);

    /// <summary>
    /// Campaigns drawn once, item by item: how many, of how many people, undecided (u), diverged (d) or repeated (r), the reason, and how far each was read at each moment. In the first four the last opinion
    /// told how many were missing, which with the measurement and the progress of the same counts gave a few read by nobody else. In the last the two measurements alone tell of 3 items more.
    /// </summary>
    [Theory]
    [InlineData(
        3, 0.502, "Agreement@0.393 Agreement@0.502 Progress@0.549 Opinion@0.555 Progress@0.889 Opinion@0.889",
        "7x2dr0:33333 3x2d0:33333 5x2d1:33333 6x20:22222 1x2dr0:00000 1x20:00000 4x2r0:22222 9x2dr1:33333 1x2d0:00000 1x2dr1:00000 1x20:02222 1x2dr1:03333 5x10:01111 70x10:11111 18x10:00000")]
    [InlineData(
        5, 0.578, "Agreement@0.286 Agreement@0.578 Progress@0.727 Opinion@0.778 Progress@1.000 Opinion@1.000",
        "12x2d0:33333 1x2u2:02222 8x2u1:22222 6x20:22222 3x2ud2:33333 1x20:02222 8x2ud1:33333 2x2ud1:00000 3x2d0:00000 1x2d1:03333 1x20:00000 1x2u1:00000 1x2d0:23333 1x2d1:33333 1x2d0:03333 16x10:11111 3x12:11111 4x11:01111 15x11:11111 6x10:00000 2x12:00000 2x11:00000 1x10:01111")]
    [InlineData(
        2, 0.795, "Agreement@0.551 Progress@0.551 Agreement@0.795 Progress@1.000 Opinion@1.076 Opinion@1.079",
        "6x2dr1:33333 3x2r0:22222 4x2d1:33333 4x2dr0:33333 1x2r0:02222 2x2d0:33333 1x2d1:03333 1x2r0:00000 72x10:11111 4x10:01111 9x10:00000")]
    [InlineData(
        5, 0.667, "Agreement@0.231 Agreement@0.667 Progress@0.841 Opinion@0.908 Progress@1.000 Opinion@1.000",
        "2x2d1:33333 3x2d0:33333 4x2ud1:33333 1x2ud1:03333 1x20:00000 1x2u1:22222 1x20:02222 2x2d0:00000 1x2ud2:23333 1x20:22222 1x2d0:03333 1x2d1:00000 1x2u1:00000 1x2ud1:23333 19x10:11111 7x12:11111 12x11:11111 1x12:00000 2x10:00000 3x10:01111 2x11:01111")]
    [InlineData(
        5, 1.000, "Progress@0.970 Agreement@0.970 Progress@0.970 Opinion@1.000 Agreement@1.060 Opinion@1.060",
        "27x2r0:222 3x20:022 10x2dr0:333 25x20:222 20x2dr1:333 9x2d0:333 3x2d0:222 23x2d1:333 3x2dr2:222 2x2dr0:223 2x2dr1:022 1x2dr2:333 1x2dr2:223 1x2dr0:222 115x10:111 14x10:011")]
    public void CampaignDrawnOnceGivesNoOtherSmallGroupBack(int limit, double closed, string screens, string items)
    {
        (double Moment, Visited)[] visits = [.. screens.Split(' ').Select(visit => visit.Split('@')).Select(visit => (double.Parse(visit[1], CultureInfo.InvariantCulture), Enum.Parse<Visited>(visit[0])))];
        double[] moments = [.. visits.Select(visit => visit.Moment).Distinct()];

        var answered = GivenBackByAnswers(new DrawnCampaign([.. items.Split(' ').SelectMany(Alike)], EveryoneTwice: false, visits) { Closed = closed }, limit, terms: 4, byAYes: false);

        Assert.False(answered);

        IEnumerable<DrawnItem> Alike(string written)
        {
            var (kind, stages) = (written[..written.IndexOf(':', StringComparison.Ordinal)], written[(written.IndexOf(':', StringComparison.Ordinal) + 1)..]);
            var (count, traits) = (int.Parse(kind.Split('x')[0], CultureInfo.InvariantCulture), kind.Split('x')[1]);
            double Reaches(char stage) => stages.Zip(moments).Where(reached => reached.First >= stage).Select(reached => reached.Second).FirstOrDefault(double.PositiveInfinity);
            return Enumerable.Repeat(new DrawnItem(new Standing(traits[0] == '2', 0, traits.Contains('u'), traits.Contains('d'), traits.Contains('r'), traits[^1] - '0'), Reaches('1'), Reaches('2'), Reaches('3')), count);
        }
    }

    /// <summary>Told the few items the last measurement has more, no category and no person says which they are.</summary>
    [Fact]
    [Trait("Kind", "Property")]
    public void LastMeasurementOfAClosedCampaignHidesTheCategoryAndThePersonThatChangedLittle()
    {
        const int limit = 5;
        string[] categories = ["a", "b", "c"], people = ["P1", "P2", "P3"];
        var conventions = new CampaignConventions(ReplicatedCounting.Once, [], SuggestionOffered: false) { Categories = categories };
        var drawn =
            from before in Gen.Int[20, 60]
            from more in Gen.Int[1, limit - 1]
            from three in Gen.Bool
            from items in Gen.Select(Gen.Int[0, 2], Gen.OneOf(0, 0, 0, 1, 1, 2), Gen.OneOf(0, 0, 0, 1, 1, 2)).Array[before + more]
            select (Before: before, Items: items.Select(item => (Left: three ? item.Item1 : 2, One: categories[item.Item2], Other: categories[item.Item3])).ToArray());

        PropertyRunner.FromProcess().Check(drawn, campaign =>
        {
            ItemReading[] ReadingsOf(int count) =>
            [
                .. campaign.Items.Take(count).SelectMany((item, at) => people.Where((_, person) => person != item.Left).Zip([item.One, item.Other], (person, category) => new ItemReading(at, person, [category], category, false, null))),
            ];
            var (before, last) = (ReadingsOf(campaign.Before), ReadingsOf(campaign.Items.Length));

            var shown = MeasurementDisclosure.Of([CampaignMeasure.Of(before, conventions), CampaignMeasure.Of(last, conventions)], limit)!;

            Assert.Equal(campaign.Items.Length, shown.Total.Items);
            Assert.All([shown.Alpha, shown.Principal], result => Assert.Equal((null, null), (result.Value, result.Items)));
            Assert.All(shown.Pairs, pair => Assert.Null(pair.Result.Items));
            KeepsTheFew(shown.Categories, category => reading => reading.Categories[0] == category[0]);
            foreach (var person in shown.Uses.GroupBy(use => use.Codes[0]))
            {
                KeepsTheFew([.. person], use => reading => reading.Person == use[0] && reading.Categories[0] == use[1]);
            }

            // No row told changed by a few, and neither did the ones hidden, all together, unless no row is told.
            void KeepsTheFew(IReadOnlyList<ShownRow> rows, Func<IReadOnlyList<string>, Func<ItemReading, bool>> of)
            {
                int Changed(ShownRow row) => ItemsOf(last, of(row.Codes)) - ItemsOf(before, of(row.Codes));
                ShownRow[] told = [.. rows.Where(row => row.Result.Items > 0)];
                Assert.All(told, row => Assert.True(Changed(row) is 0 or >= limit));
                Assert.True(told is [] || rows.Except(told).Sum(Changed) is 0 or >= limit);
            }
        });

        static int ItemsOf(ItemReading[] readings, Func<ItemReading, bool> counts) => readings.Where(counts).DistinctBy(reading => reading.Item).Count();
    }

    // Of 327 read or half read by two, 6 divergences open and 1 resolved; and of 305, 5 nobody read and no divergence open: the sums of the three screens gave the 6 with the 1, and the 5.
    [Theory]
    [InlineData(20, 0, 6, 1)]
    [InlineData(0, 5, 0, 0)]
    public void ScreensOfOneMomentInAnyOrderHideTheFewOpenAndTheFewUnread(int waiting, int unread, int open, int resolved)
    {
        var diverged = new Standing(true, 0, Undecided: false, Diverged: true, Repeated: false);
        DrawnItem[] items =
        [
            .. Enumerable.Repeat(new DrawnItem(diverged with { Diverged = false }, Before, Before, After), 300),
            .. Enumerable.Repeat(new DrawnItem(diverged with { Diverged = false }, Before, After, After), waiting),
            .. Enumerable.Repeat(new DrawnItem(diverged with { Diverged = false }, After, After, After), unread),
            .. Enumerable.Repeat(new DrawnItem(diverged, Before, Before, After), open), .. Enumerable.Repeat(new DrawnItem(diverged, Before, Before, Before), resolved),
        ];
        Visited[] screens = Enum.GetValues<Visited>();

        var orders = from first in screens from second in screens from third in screens where first != second && second != third && first != third select new[] { first, second, third };

        Assert.All(orders, order =>
        {
            var answered = GivenBackByAnswers(new DrawnCampaign(items, EveryoneTwice: true, [.. order.Select(screen => (Moment, screen))]), limit: 10, Terms);

            Assert.False(answered);
        });
    }

    // Of four, two read by two when the progress told, and three measured after it: the difference is one item read since, or two and one of the first undecided, and the screens tell the same of both.
    [Fact]
    [Trait("Kind", "Property")]
    public void ThreeMeasuredAfterTwoToldDoNotSayHowManyWereReadSince()
    {
        var alike = new Standing(OfTwo: true, Stage: 0, Undecided: false, Diverged: false, Repeated: false);
        DrawnItem first = new(alike, Start, Start, After), since = new(alike, Moment, Moment, After), unread = new(alike, After, After, After);
        DrawnItem undecided = first with { Kind = alike with { Undecided = true, Reason = 1 } };
        (double, Visited)[] visits = [(Before, Visited.Progress), (Moment, Visited.Agreement)];
        DrawnCampaign[] campaigns = [new([first, first, since, unread], EveryoneTwice: true, visits), new([first, undecided, since, since], EveryoneTwice: true, visits)];

        Assert.All(campaigns, campaign => Assert.False(GivenBackByAnswers(campaign, limit: 2, Terms)));
        var told = campaigns.Select(campaign => new WatchedCampaign(campaign, limit: 2).Visits().Last().Select(number => (number.Name, number.Told)).ToArray()).ToArray();
        Assert.Contains(("measured", 3), told[0]);
        Assert.Equal(told[0], told[1]);
    }

    // Of 230, 73 read by two, one of them undecided and so not measured: the progress told again with the opinion gave the 73, since the opinion would have given the one too, and only then the opinion held back.
    [Fact]
    [Trait("Kind", "Property")]
    public void ProgressToldWithTheOpinionHidesWhatTheOpinionWouldHoldBack()
    {
        var alike = new Standing(OfTwo: true, Stage: 0, Undecided: false, Diverged: false, Repeated: false, Reason: 0);
        var diverged = alike with { Diverged = true };
        DrawnItem[] items =
        [
            .. Enumerable.Repeat(new DrawnItem(alike, Before, Before, After), 60), new DrawnItem(diverged with { Undecided = true }, Before, Before, After),
            .. Enumerable.Repeat(new DrawnItem(diverged, Before, Before, After), 6), .. Enumerable.Repeat(new DrawnItem(diverged, Before, Before, Before), 6),
            .. Enumerable.Repeat(new DrawnItem(alike, Before, After, After), 18), .. Enumerable.Repeat(new DrawnItem(alike, After, After, After), 139),
        ];

        var answered = GivenBackByAnswers(new DrawnCampaign(items, EveryoneTwice: true, [(Start, Visited.Progress), (Moment, Visited.Agreement), (Moment, Visited.Opinion)]), limit: 3, Terms);

        Assert.False(answered);
    }

    // Of 238, 6 nobody had read are then read by two: the opinion says nothing is left to read, and only the measurement after it says nothing went on since the one before, which gives the 6.
    [Fact]
    [Trait("Kind", "Property")]
    public void MeasurementAfterTheOpinionHidesWhatItAloneConfirms()
    {
        var alike = new Standing(OfTwo: true, Stage: 0, Undecided: false, Diverged: false, Repeated: false, Reason: 0);
        var alone = alike with { OfTwo = false };
        var diverged = alike with { Diverged = true };
        DrawnItem[] items =
        [
            .. Enumerable.Repeat(new DrawnItem(alone, Start, Start, Start), 156), .. Enumerable.Repeat(new DrawnItem(alone, Before, Before, Before), 10),
            .. Enumerable.Repeat(new DrawnItem(alike, Start, Start, Start), 51), .. Enumerable.Repeat(new DrawnItem(alike, Start, Before, Before), 11), .. Enumerable.Repeat(new DrawnItem(alike, Before, Before, Before), 6),
            .. Enumerable.Repeat(new DrawnItem(diverged, Start, Start, Before), 2), .. Enumerable.Repeat(new DrawnItem(diverged, Start, Start, After), 2),
        ];
        (double, Visited)[] visits = [(Start, Visited.Progress), (Before, Visited.Progress), (Before, Visited.Agreement), (Moment, Visited.Opinion), (Moment, Visited.Agreement)];

        var answered = GivenBackByAnswers(new DrawnCampaign(items, EveryoneTwice: false, visits), limit: 10, Terms);

        Assert.False(answered);
    }

    // Of 6 divergences open, 5 left the set for one reason, told while the other was hidden: the 6 less the 5 more of that reason gave the one still open.
    [Theory]
    [Trait("Kind", "Property")]
    [InlineData(3)]
    [InlineData(5)]
    public void ReasonToldAloneDoesNotGiveTheFewStillOpen(int limit)
    {
        var alike = new Standing(OfTwo: true, Stage: 0, Undecided: false, Diverged: false, Repeated: false, Reason: 0);
        var diverged = alike with { Diverged = true };
        DrawnItem[] items =
        [
            .. Enumerable.Repeat(new DrawnItem(alike, Start, Start, Start), 276),
            .. Enumerable.Repeat(new DrawnItem(alike with { Undecided = true, Reason = 1 }, Start, Start, Start), 21), .. Enumerable.Repeat(new DrawnItem(alike with { Undecided = true, Reason = 2 }, Start, Start, Start), 8),
            .. Enumerable.Repeat(new DrawnItem(diverged with { Reason = 1 }, Start, Start, Moment), 5), new DrawnItem(diverged, Start, Start, After),
        ];

        var answered = GivenBackByAnswers(new DrawnCampaign(items, EveryoneTwice: true, [(Before, Visited.Opinion), (Moment, Visited.Opinion)]), limit, Terms);

        Assert.False(answered);
    }

    /// <summary>Fails when the screens give a small group back, save one that a yes of the opinion gives back with what was told before it: the opinion never hides an answer.</summary>
    /// <param name="byAYes">Whether to look also for what a yes gives back, which fails nothing by itself.</param>
    /// <returns>Whether a yes gave one back, when looked for.</returns>
    private static bool GivenBackByAnswers(DrawnCampaign campaign, int limit, int terms, bool byAYes = true)
    {
        HashSet<(string, double)> told = [];
        var byAnswers = false;
        foreach (var numbers in new WatchedCampaign(campaign, limit).Visits())
        {
            // Told by fewer terms, a group the agreement gives back alone may look like another: what the shorter sums find is tried again with all of them.
            IReadOnlyList<string> GivenBack(bool withTheYes)
            {
                ToldNumber[] all = [.. numbers.Select(number => number with { Settled = told.Contains((number.Name, number.Moment)) || (withTheYes && number.IsYes) })];
                var found = ScreensAttack.Of(all, campaign.EveryoneTwice, limit, terms);
                return found is [] || terms == Terms ? found : ScreensAttack.Of(all, campaign.EveryoneTwice, limit, Terms);
            }

            var givenBack = GivenBack(withTheYes: true);
            Assert.True(givenBack is [], string.Join('\n', givenBack));
            byAnswers |= byAYes && numbers.Any(number => number.IsYes) && GivenBack(withTheYes: false) is not [];
            told.UnionWith(numbers.Select(number => (number.Name, number.Moment)));
        }

        return byAnswers;
    }
}
