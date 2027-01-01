using System.Collections.Concurrent;
using Core.Agreement;
using Core.Tests.Support.Harness;
using CsCheck;

namespace Core.Tests.Properties.Measuring;

/// <summary>What holds between the screens that tell the counts of a campaign: no sum or difference of the numbers of the progress, of the agreement and of the opinion gives back how many items a small group has.</summary>
public sealed class CampaignScreensPropertyTests
{
    private const int Terms = 5, TermsToConfirm = 6;
    private const double Start = 0.25, Before = 0.5, Moment = 1, After = 2;

    // Each part draws its share of the declared cases, under the whole deadline.
    private const int Parts = 4;

    [Theory]
    [Trait("Kind", "Property")]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(10)]
    public void NoSumOrDifferenceOfTheScreensGivesASmallGroupBack(int limit) => Weighs(DrawnCampaign.Drawn, limit, Terms);

    /// <summary>The opinion never hides an answer, so what a yes gives back with the screens before it is left out.</summary>
    [Theory]
    [Trait("Kind", "Property")]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(10)]
    public void OnlyTheAnswersOfTheOpinionGiveASmallGroupBack(int limit) => Weighs(DrawnCampaign.Judged, limit, terms: 4);

    /// <summary>The opinion of before decision 0123, which counted as resolved the item whose resolution chose a reading that did not decide, and the one of after it, which leaves it out, give no small group back side by side.</summary>
    [Theory]
    [Trait("Kind", "Property")]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(10)]
    public void OpinionsOfBeforeAndAfterTheUndecidedWereLeftOutGiveNoSmallGroupBack(int limit)
    {
        var recounted = 0;
        Weighs(DrawnCampaign.Recounted, limit, terms: 4, campaign =>
        {
            double[] opinions = [.. campaign.Visits.Where(visit => visit.Screen is Visited.Opinion).Select(visit => visit.Moment)];
            _ = opinions.Length > 1 && campaign.At(opinions[0]).Any(item => item.OnceResolved) ? Interlocked.Increment(ref recounted) : 0;
        });

        Assert.True(recounted > 0, "No campaign drawn had an item that the two opinions count apart.");
    }

    /// <summary>The last measurement of a closed campaign is told however few items it has more: the difference to the one before it is the only group it gives back, and the progress and the opinion weigh it.</summary>
    [Theory]
    [Trait("Kind", "Property")]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(10)]
    public void LastMeasurementOfAClosedCampaignGivesNoOtherSmallGroupBack(int limit)
    {
        var close = 0;
        Weighs(DrawnCampaign.Closing, limit, terms: 4, campaign =>
        {
            long[] measured = [.. new WatchedCampaign(campaign, limit).Visits().Last().Where(number => number.Name == "measured").Select(number => number.Told)];
            _ = measured is [var before, var last] && last > before && last - before < limit ? Interlocked.Increment(ref close) : 0;
        });

        Assert.True(close > 0, "No campaign drawn told a last measurement a few items after the one before it.");
    }

    /// <summary>With some items emptied from one screen to the next, the total falls, and what is left of it gives no small group back either.</summary>
    [Theory]
    [Trait("Kind", "Property")]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(10)]
    public void ScreensGiveNoSmallGroupBackWhenItemsAreEmptiedBetweenThem(int limit) =>
        Weighs(Gen.OneOf(DrawnCampaign.Emptied(DrawnCampaign.Drawn), DrawnCampaign.Emptied(DrawnCampaign.Judged), DrawnCampaign.Emptied(DrawnCampaign.Closing), DrawnCampaign.Emptied(DrawnCampaign.Closing, afterClosed: true)), limit, terms: 4);

    // Drawn once each, with the items emptied written from a on. In the second, 61 items less 53 decided and 7 of the rest are 1 waiting. In the last, 3 were emptied between the two opinions, which tell
    // no total: the first one told, only the last opinion's, comes after them.
    [Theory]
    [Trait("Kind", "Property")]
    [InlineData(
        5, double.PositiveInfinity, "Progress@0.4261550965491808 Agreement@0.4261550965491808 Progress@0.4261550965491808 Agreement@0.4261550965491808 Progress@0.4261550965491808",
        "4x20:2 34x20:0 15x20:1 7x2d0:0 1x2d0:3 3x2d1:0 2x2r0:1 8x20:a 2x2d0:1 2x2d2:1 1x2r0:0 1x2d2:b 2x20:c 1x2d0:a 1x2dr0:0 40x10:1 37x10:0 4x10:b 3x10:a")]
    [InlineData(
        3, double.PositiveInfinity, "Agreement@0.2614426314314364 Agreement@0.7771005577559383 Progress@0.8907528925244093 Progress@1.2593266563010308 Progress@1.5444236313345234",
        "1x20:0bbbb 1x2d0:13333 2x2d0:03333 2x20:01222 1x20:00022 2x20:02222 1x2d1:0dddd 3x20:00222 2x2d0:0aaaa 2x20:0aaaa 1x2u1:01222 1x2d2:03333 1x2u1:00022 1x20:1cccc 1x2u1:02222 1x2ud2:0dddd 1x2d1:03333 1x2u1:0aaaa 1x20:2cccc 1x2d0:00133 1x2d0:33333 11x10:0bbbb 25x10:01111 8x10:11111 3x10:00011 2x11:00011 8x10:1bbbb 2x10:0aaaa 4x10:00111 1x11:01111")]
    [InlineData(
        10, 0.2506759702677319, "Agreement@0.24997728780371758 Opinion@0.32300941947784606 Progress@0.32300941947784606 Agreement@0.5049132795685316 Progress@0.5110830843528997 Opinion@0.6313634781778451",
        "4x20:11111 10x20:22222 2x2d0:0aaaa 6x2d0:00000 1x2d1:0aaaa 1x2d0:11111 9x20:0aaaa 1x2d0:22222 27x20:00000 1x20:2cccc 3x2u1:00000 1x2u1:0aaaa 1x2d1:00000 2x2u2:00000 36x10:00000 10x10:0aaaa 10x10:1bbbb 10x10:11111 1x12:00000 1x11:0aaaa 1x10:0bbbb")]
    [InlineData(
        10, double.PositiveInfinity, "Progress@0.7037831241220245 Agreement@0.7037831241220245 Progress@0.7037831241220245 Agreement@0.7037831241220245 Progress@0.7037831241220245",
        "5x20:c 3x20:0 9x20:2 2x2d0:3 1x2d0:0 1x20:a 46x10:1 21x10:0 11x10:b 2x12:0 2x10:a")]
    public void ItemEmptiedBeforeTheFirstTotalLeavesTheScreensNotAgreeing(int limit, double closed, string screens, string items)
    {
        HashSet<PassedOver> kinds = [];

        _ = GivenBackByAnswers(WrittenCampaign.Read(closed, screens, items), limit, Terms, byAYes: false, (kind, _) => kinds.Add(kind));

        Assert.Equal([PassedOver.EmptiedUnseen], kinds);
    }

    // Drawn once each. Some total was told before the first still on the screens, and the progress says that it fell: the counts no longer have to add up, and give nothing back.
    [Theory]
    [Trait("Kind", "Property")]
    [InlineData(
        2, double.PositiveInfinity, "Progress@0.307554855418545 Agreement@0.7833398860823628 Progress@0.7833398860823628 Progress@1.4366425618413354 Agreement@1.4366425618413354",
        "9x20:002 18x20:022 17x20:222 1x2d0:133 1x2dr0:133 1x2u1:022 4x20:122 1x2d1:033 2x2d0:033 1x2d0:023 1x2d0:333 2x2d0:003 1x2r0:022 1x2d1:003 75x10:011 28x10:001 33x10:111 2x10:1bb 1x10:0aa")]
    [InlineData(
        2, double.PositiveInfinity, "Progress@0.6894319348321158 Progress@0.8008815522817704 Agreement@0.8480697498183556 Agreement@0.8673597218462514 Progress@0.8673597218462514",
        "13x20:2222 3x2d0:1111 3x20:0000 5x20:1222 2x20:0022 3x2d0:1333 2x2d0:3333 3x20:0111 2x20:0122 1x2d0:1233 1x2d0:2233 1x20:1ccc 2x20:0011 1x2d0:1223 3x20:1122 1x2d2:0111 1x2d0:0011 1x20:1111 1x20:2ccc 39x10:1111 2x10:0000 1x10:0bbb 6x10:0111 1x10:0011")]
    [InlineData(
        2, 0.23854246704068893, "Agreement@0.27247075797412584 Opinion@0.3878101454072139 Opinion@0.657812187676934 Progress@1.0185851840068376",
        "2x20:00aa 2x20:11bb 3x20:1111 1x2d0:11bb 2x20:111b 5x20:2222 2x2d1:1111 1x2d0:2333 5x20:000a")]
    public void FallTheProgressSaysLeavesNothingGivenBack(int limit, double closed, string screens, string items) =>
        Assert.Empty(KindsOf(WrittenCampaign.Read(closed, screens, items), limit, terms: Terms));

    // Drawn once: 126 less 72 missing are 54 read, 59 less 24 waiting are 35 of them of one person, and of the 19 of two people 17 are measured, so 2 are not. The yes of the opinion before gives the same 2, and the opinion does not say them.
    [Theory]
    [InlineData(3)]
    [InlineData(5)]
    public void TwoItemsTheYesOfTheOpinionBeforeGaveAreNotToldAgain(int limit)
    {
        List<PassedOver> kinds = [];
        var campaign = WrittenCampaign.Read(
            0.616, "Agreement@0.511 Agreement@0.679 Progress@0.735 Opinion@0.898 Opinion@1.047 Progress@1.191",
            "3x20:011111 1x2d0:011111 9x20:111111 8x2d0:000000 8x20:000000 6x20:122222 7x20:222222 1x2d0:133333 7x2d0:111111 3x2d0:333333 1x2ud2:111111 1x2ud1:000000 1x2ud1:333333 1x2u1:000000 1x2u1:222222 1x2ud1:011111 1x2d1:000000 1x2d1:111111 1x2ud2:000000 1x2d2:111111 31x10:111111 1x11:000000 27x10:000000 1x12:111111 2x10:011111 1x11:111111");

        _ = GivenBackByAnswers(campaign, limit, terms: 4, byAYes: false, (kind, _) => kinds.Add(kind));

        Assert.Empty(kinds);
    }

    /// <summary>
    /// Campaigns drawn once, item by item: how many, of how many people, undecided (u), diverged (d) or repeated (r), the reason, and how far each was read at each moment. Those with a kind the rule does
    /// not hide, and each keeps the kind it is of. In the first five, with none, the last opinion would tell how many are missing, which gives as many as the yes of the one before.
    /// </summary>
    [Theory]
    [InlineData(
        null, 3, 0.502, "Agreement@0.393 Agreement@0.502 Progress@0.549 Opinion@0.555 Progress@0.889 Opinion@0.889",
        "7x2dr0:33333 3x2d0:33333 5x2d1:33333 6x20:22222 1x2dr0:00000 1x20:00000 4x2r0:22222 9x2dr1:33333 1x2d0:00000 1x2dr1:00000 1x20:02222 1x2dr1:03333 5x10:01111 70x10:11111 18x10:00000")]
    [InlineData(
        null, 5, 0.578, "Agreement@0.286 Agreement@0.578 Progress@0.727 Opinion@0.778 Progress@1.000 Opinion@1.000",
        "12x2d0:33333 1x2u2:02222 8x2u1:22222 6x20:22222 3x2ud2:33333 1x20:02222 8x2ud1:33333 2x2ud1:00000 3x2d0:00000 1x2d1:03333 1x20:00000 1x2u1:00000 1x2d0:23333 1x2d1:33333 1x2d0:03333 16x10:11111 3x12:11111 4x11:01111 15x11:11111 6x10:00000 2x12:00000 2x11:00000 1x10:01111")]
    [InlineData(
        null, 2, 0.795, "Agreement@0.551 Progress@0.551 Agreement@0.795 Progress@1.000 Opinion@1.076 Opinion@1.079",
        "6x2dr1:33333 3x2r0:22222 4x2d1:33333 4x2dr0:33333 1x2r0:02222 2x2d0:33333 1x2d1:03333 1x2r0:00000 72x10:11111 4x10:01111 9x10:00000")]
    [InlineData(
        null, 5, 0.667, "Agreement@0.231 Agreement@0.667 Progress@0.841 Opinion@0.908 Progress@1.000 Opinion@1.000",
        "2x2d1:33333 3x2d0:33333 4x2ud1:33333 1x2ud1:03333 1x20:00000 1x2u1:22222 1x20:02222 2x2d0:00000 1x2ud2:23333 1x20:22222 1x2d0:03333 1x2d1:00000 1x2u1:00000 1x2ud1:23333 19x10:11111 7x12:11111 12x11:11111 1x12:00000 2x10:00000 3x10:01111 2x11:01111")]
    [InlineData(
        null, 3, 0.599, "Agreement@0.568 Agreement@0.752 Progress@0.891 Opinion@0.986 Progress@1.045 Opinion@1.101",
        "36x20:000000 1x2d1:333333 1x2r0:000000 28x20:111111 3x2u1:111111 12x20:222222 5x2r0:111111 1x2d1:000000 1x2u2:122222 2x20:011111 1x20:122222 1x2d0:333333 4x2d0:000000 1x2u1:000000 1x2ur1:000000 96x10:000000 112x10:111111 5x11:111111 1x11:011111 1x12:000000 6x10:011111 1x12:111111 4x11:000000")]
    [InlineData(
        nameof(PassedOver.MomentsMixed), 2, 0.359, "Agreement@0.321 Progress@0.321 Progress@0.413 Agreement@0.419 Opinion@0.693 Opinion@0.934",
        "41x20:00000 1x2d1:13333 15x2d0:00000 12x20:22222 1x2d2:00000 2x20:11111 3x20:01111 2x2d1:00000 1x2u1:12222 3x2u2:00000 1x2u1:22222 1x2u1:00000 3x2d0:33333 3x20:12222 1x2d0:23333 54x10:00000 29x10:11111 2x12:00000 1x11:00000 1x12:11111 1x10:01111 1x11:11111")]
    [InlineData(
        nameof(PassedOver.StillTheSameFew), 3, 0.420, "Progress@0.330 Agreement@0.384 Progress@0.384 Opinion@0.384 Agreement@0.690 Opinion@0.777",
        "45x20:0000 20x20:2222 12x2d0:0000 1x2d1:2333 2x2d0:1133 6x2d1:0000 1x2u2:2222 1x2u1:2222 1x2d2:0000 5x20:1222 3x2u1:0000 6x2d0:3333 1x2u2:0000 3x20:0011 1x20:0222 1x2d0:2333 2x2d0:1333 1x20:0111 1x2d1:3333 1x20:0122 1x20:0022 3x12:0000 77x10:1111 11x11:0000 159x10:0000 4x10:0011 9x10:0111 1x11:1111 2x12:1111")]
    public void CampaignDrawnOnceKeepsTheKindItIsOf(string? kind, int limit, double closed, string screens, string items)
    {
        HashSet<string> kinds = [];

        _ = GivenBackByAnswers(WrittenCampaign.Read(closed, screens, items), limit, terms: 4, byAYes: false, (found, _) => kinds.Add(found.ToString()));

        Assert.Equal(kind is null ? [] : [kind], kinds);
    }

    // Drawn once each: the few divergences the agreement tells would be told to be all still open. In the last some items were emptied.
    [Theory]
    [InlineData(
        3, 0.7697, "Progress@0.6146 Agreement@0.6146 Opinion@0.6146 Progress@0.6146 Agreement@0.7697 Opinion@0.7697",
        "9x2d0:33 4x2d1:00 17x20:22 4x20:00 21x2d1:33 1x20:01 2x20:11 2x2d1:11 1x2d2:00 1x2d0:02 1x20:12 1x2d0:01 1x2d0:00 1x2d2:12 128x10:11 4x10:01 19x10:00")]
    [InlineData(
        5, 1.000, "Progress@0.970 Agreement@0.970 Progress@0.970 Opinion@1.000 Agreement@1.060 Opinion@1.060",
        "27x2r0:222 3x20:022 10x2dr0:333 25x20:222 20x2dr1:333 9x2d0:333 3x2d0:222 23x2d1:333 3x2dr2:222 2x2dr0:223 2x2dr1:022 1x2dr2:333 1x2dr2:223 1x2dr0:222 115x10:111 14x10:011")]
    [InlineData(
        5, 0.5071401347413282, "Progress@0.4753043416087708 Agreement@0.47787343865687515 Agreement@0.7700390207464187 Opinion@0.7817364109069215 Progress@0.7817364109069215 Opinion@0.8768916173418362",
        "4x20:00aaa 7x20:22222 21x20:11111 1x2d2:22333 25x20:00000 5x20:00111 3x20:11222 1x2d0:00000 1x2d0:00111 1x2d0:00aaa 1x20:222cc 2x2ud2:00000 1x2u1:11111 1x2d0:11111 1x20:22ccc 1x2u1:00000 1x20:0000a")]
    [InlineData(
        3, double.PositiveInfinity, "Progress@0.2797998490477247 Progress@0.2846961432827446 Agreement@0.2846961432827446 Progress@0.2846961432827446 Agreement@0.2846961432827446",
        "32x20:11 96x20:00 9x20:22 2x2d0:22 10x2d0:00 6x2r0:00 2x2d0:11 1x2r0:11 1x2d2:00 1x2d1:11 1x2dr0:11")]
    public void CampaignDrawnOnceDoesNotTellThatItsFewDivergencesAreAllOpen(int limit, double closed, string screens, string items)
    {
        List<PassedOver> kinds = [];

        _ = GivenBackByAnswers(WrittenCampaign.Read(closed, screens, items), limit, Terms, byAYes: false, (found, _) => kinds.Add(found));

        Assert.Empty(kinds);
    }

    /// <summary>The repeated item whose divergence was resolved before the measurement, which only the opinion counts, is hidden or is of a kind the rule is known not to hide.</summary>
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void RepeatedDivergenceTheMeasurementLeavesOutIsHiddenOrOfAKnownKind(int limit)
    {
        List<PassedOver> kinds = [];
        var campaign = WrittenCampaign.Read(
            double.PositiveInfinity,
            "Opinion@0.22528449262772982 Progress@0.22528449262772982 Agreement@0.22528449262772982 Agreement@1.460993422086953 Progress@1.7201535491077014 Opinion@1.730617656153275",
            "10x20:0222 6x20:1222 3x2d0:0333 1x2dr0:1333 59x10:0111 19x10:1111");

        _ = GivenBackByAnswers(campaign, limit, terms: 4, byAYes: false, (found, _) => kinds.Add(found));

        Assert.DoesNotContain(PassedOver.None, kinds);
    }

    // Drawn once: 162 items less the 116 of one reading and the 27 measured are 19 nobody had read, and less the 17 of the rest told with the last opinion, 2 read since. With 5 emptied in each of two of its
    // groups, and not 1, the limit 5 gave them too. Where the progress says that the total fell, the ones gone may be among the 143 and the 17 give nothing back: they are told.
    [Theory]
    [InlineData(3, 1, "84 decided, 17 waiting, 13 read twice, 61 rest, 162 items, 128 decided, 17 waiting, 28 read twice, 17 rest, 162 items, 27 measured, 2 diverged, 116 of one reading, 0 undecided, 0 repeated, 28 measured, 2 diverged, 0 undecided, 0 repeated, 0 opinion open")]
    [InlineData(5, 1, "33 decided, 13 waiting, 119 rest, 165 items, 27 measured, 2 diverged, 116 of one reading, 0 undecided, 0 repeated, 28 measured, 2 diverged, 0 undecided, 0 repeated, 0 opinion open")]
    [InlineData(5, 5, "84 decided, 17 waiting, 13 read twice, 61 rest, 162 items, 128 decided, 17 waiting, 28 read twice, 17 rest, 162 items, 27 measured, 2 diverged, 116 of one reading, 0 undecided, 0 repeated, 28 measured, 2 diverged, 0 undecided, 0 repeated, 0 opinion open")]
    public void FewReadBetweenTheMeasurementAndTheLastOpinionAreNotGivenBack(int limit, int emptied, string told)
    {
        var campaign = WrittenCampaign.Read(
            0.8864011382626569,
            "Progress@0.2682755241446745 Opinion@0.5543796529558919 Progress@0.6531902378512361 Agreement@0.8820237691084121 Agreement@1.0522009797871896 Opinion@1.0805461011949176",
            $"5x20:000222 4x20:112222 7x20:000111 1x20:022222 1x20:000011 1x2d0:111111 6x20:011222 3x20:122222 1x20:111222 1x20:000122 2x20:001222 1x2u1:000000 4x20:011111 3x20:012222 3x20:111111 1x20:0aaaaa 3x20:000000 1x2d0:222333 1x2d0:122333 1x2d0:000111 32x10:111111 26x10:000111 29x10:011111 1x11:000000 2x11:011111 1x12:111111 {emptied}x10:0aaaaa 9x10:001111 1x10:000011 12x10:000000 {emptied}x10:00aaaa");

        Assert.Empty(KindsOf(campaign, limit));
        Assert.Equal(told, string.Join(", ", new WatchedCampaign(campaign, limit).Visits().Last().Select(number => $"{number.Told} {number.Name}")));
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

    // Drawn once: 43 items less 16 of one person, the 14 of the rest and the 11 measured are 2, repeated ones two people read. The yes of the opinion, that no divergence is open, gave them with the measurement
    // before; the one after it has the same counts and gives the very same 2. Without the yes, the 3 that diverged may be open, and no sum counts a group.
    [Theory]
    [InlineData(3)]
    [InlineData(5)]
    public void MeasurementOfTheSameCountsOnlyGivesWhatTheYesOfTheOpinionAtItsMomentGave(int limit)
    {
        var campaign = WrittenCampaign.Read(
            double.PositiveInfinity,
            "Agreement@0.6112183017615981 Progress@0.6305733259933272 Opinion@0.6305733259933272 Agreement@0.6305733259933272 Progress@0.6305733259933272 Opinion@0.6305733259933272",
            "5x20:00 1x2d0:00 3x2d0:33 8x20:22 2x2r0:22 2x2dr0:00 1x2r0:00 16x10:11 4x10:00 1x12:00");

        Assert.Equal([PassedOver.AlreadyByAYes], KindsOf(campaign, limit));
        Assert.Empty(KindsOf(campaign, limit, number => !number.IsYes));
    }

    // The same campaign, and 2 items of one person read after the measurement: as many as the yes gave, and not the same. The rule hides the 31 decided that would tell them; told here, they are a leak.
    [Fact]
    public void AsManyItemsAsTheYesGaveAreStillALeakWhenTheyAreOthers()
    {
        const string Screens = "Agreement@0.61 Progress@0.63 Opinion@0.63 Agreement@0.63 Progress@0.70", Items = "5x20:000 1x2d0:000 3x2d0:333 8x20:222 2x2r0:222 2x2dr0:000 1x2r0:000 16x10:111 1x12:000 ";

        Assert.Equal([PassedOver.AlreadyByAYes], KindsOf(WrittenCampaign.Read(double.PositiveInfinity, Screens, Items + "4x10:000"), limit: 3, LeftToldWithTheLimitThree, hiding: false));
        Assert.Equal([PassedOver.AlreadyByAYes, PassedOver.None], KindsOf(WrittenCampaign.Read(double.PositiveInfinity, Screens, Items + "2x10:000 2x10:001"), limit: 3, LeftToldWithTheLimitThree, hiding: false));
    }

    // Told the 72 missing of the last opinion, which the rule hides: 126 less them are 54 read, 59 less 24 waiting are 35 of them of one person, and of the 19 of two people 17 are measured, so 2 are not. The
    // yes of the first opinion had given the same 2; heard only from the last one, with the 72, it did not come before them.
    [Fact]
    public void ItemsTheYesGivesOnlyAfterwardsAreStillALeak()
    {
        const double AfterTheFirstYes = 1;
        var campaign = WrittenCampaign.Read(
            0.616, "Agreement@0.511 Agreement@0.679 Progress@0.735 Opinion@0.898 Opinion@1.047 Progress@1.191",
            "3x20:011111 1x2d0:011111 9x20:111111 8x2d0:000000 8x20:000000 6x20:122222 7x20:222222 1x2d0:133333 7x2d0:111111 3x2d0:333333 1x2ud2:111111 1x2ud1:000000 1x2ud1:333333 1x2u1:000000 1x2u1:222222 1x2ud1:011111 1x2d1:000000 1x2d1:111111 1x2ud2:000000 1x2d2:111111 31x10:111111 1x11:000000 27x10:000000 1x12:111111 2x10:011111 1x11:111111");

        Assert.Equal([PassedOver.AlreadyByAYes], KindsOf(campaign, limit: 3, Heard, hiding: false));
        Assert.Equal([PassedOver.None], KindsOf(campaign, limit: 3, number => Heard(number) && (!number.IsYes || number.Moment > AfterTheFirstYes), hiding: false));

        static bool Heard(ToldNumber number) => LeftToldWithTheLimitThree(number) || (number.Name == "opinion missing" && number.Moment > AfterTheFirstYes);
    }

    // Drawn once: 164 items less 157 read twice and 5 waiting are 2 nobody read, and so are 164 less the 130 measured, 17 of one reading, 9 undecided and 6 repeated.
    [Theory]
    [InlineData(3)]
    [InlineData(5)]
    public void FewTheAgreementGivesWithTheTotalAreNotTold(int limit) =>
        Assert.Empty(KindsOf(WrittenCampaign.Read(double.PositiveInfinity, "Agreement@0.26998980350829105 Agreement@0.9734962338325698 Progress@0.9893065530775821 Progress@1.3299638181899285 Progress@1.4624684608363696", "60x20:02222 29x20:12222 7x2d0:13333 1x2u1:22222 5x2u1:02222 1x2d2:13333 2x20:01122 10x2d0:02233 2x2d0:01133 12x2d0:03333 4x2d0:02223 7x20:01222 1x2d0:02333 1x2d1:13333 1x2d0:01233 3x2r0:12222 2x20:22222 2x2u2:02222 1x20:00022 1x2ud1:01233 1x2u1:01222 2x2d0:02222 1x2u2:01122 1x2dr0:12233 1x2u2:00022 1x2d0:01222 1x2d1:01233 1x2ur2:02222 1x2r0:02222 1x2d0:12233 1x2ud1:02233"), limit));

    // The two screens of that campaign, with every number told. In the second case 2 items are waiting. In the third one more was read once and emptied before the progress, which is not why the 2 come. In
    // the last one the agreement comes after.
    [Theory]
    [InlineData("Agreement@0.973 Progress@0.989", "91x20:22 19x2d0:33 6x2u1:22 1x2d2:33 2x20:11 17x2d0:22 2x2d0:11 7x20:12 1x2d0:23 1x2d1:33 2x2d0:12 4x2r0:22 2x2u2:22 1x20:00 1x2ud1:12 1x2u1:12 1x2u2:11 1x2dr0:22 1x2u2:00 1x2d1:12 1x2ur2:22 1x2ud1:22")]
    [InlineData("Agreement@0.973 Progress@0.989", "91x20:22 19x2d0:33 6x2u1:22 1x2d2:33 2x20:11 17x2d0:22 4x2d0:12 7x20:12 1x2d0:23 1x2d1:33 4x2r0:22 2x2u2:22 1x20:00 1x2ud1:12 1x2u1:12 1x2u2:12 1x2dr0:22 1x2u2:00 1x2d1:12 1x2ur2:22 1x2ud1:22")]
    [InlineData("Agreement@0.973 Progress@0.989", "91x20:22 19x2d0:33 6x2u1:22 1x2d2:33 2x20:11 17x2d0:22 4x2d0:12 7x20:12 1x2d0:23 1x2d1:33 4x2r0:22 2x2u2:22 1x20:00 1x2ud1:12 1x2u1:12 1x2u2:12 1x2dr0:22 1x2u2:00 1x2d1:12 1x2ur2:22 1x2ud1:22 1x20:1b")]
    [InlineData("Progress@0.973 Agreement@0.989", "91x20:22 19x2d0:33 6x2u1:22 1x2d2:33 2x20:11 17x2d0:22 2x2d0:11 7x20:12 1x2d0:23 1x2d1:33 2x2d0:12 4x2r0:22 2x2u2:22 1x20:00 1x2ud1:12 1x2u1:12 1x2u2:11 1x2dr0:22 1x2u2:00 1x2d1:12 1x2ur2:22 1x2ud1:22")]
    public void FewTheAgreementGivesWithTheTotalAreALeakWhenTold(string screens, string items) =>
        Assert.Equal([PassedOver.None], KindsOf(WrittenCampaign.Read(double.PositiveInfinity, screens, items), limit: 3, hiding: false));

    // Without the total, the 3 decided, the 3 waiting and the 5 of the rest less the 7 measured and the 3 of one reading are 1. In the first case it is the repeated one the agreement told, and that no item
    // was left unread is a sum of six numbers. In the second none was repeated, and it is the one nobody read.
    [Theory]
    [InlineData(nameof(PassedOver.SameByALongerSum), "2x20:22 1x2d0:02 1x2r0:02 3x20:12 1x2d0:33 3x10:01")]
    [InlineData(nameof(PassedOver.None), "2x20:22 1x2d0:02 1x20:00 3x20:12 1x2d0:33 3x10:01")]
    public void FewTheAgreementTellsOnlyPassWhenALongerSumSaysTheyAreTheSame(string kind, string items)
    {
        var campaign = WrittenCampaign.Read(double.PositiveInfinity, "Progress@1 Agreement@2", items);

        var kinds = KindsOf(campaign, limit: 3, number => !number.IsTotal, hiding: false, terms: Terms);

        Assert.Equal([kind], kinds.Select(one => one.ToString()));
    }

    // Decision 0109, with the limit of five: 3 items are repeated or undecided, so neither measured nor of one reading, and the opinion says all of them are read. Where its resolved, its set and the total
    // of the campaign would give the 3 back with the agreement, it tells neither of the first two. The last three it tells as it did.
    [Theory]
    [InlineData("Agreement@1 Opinion@2", "97x20:22 3x2r0:22", false, false)]
    [InlineData("Agreement@1 Opinion@2", "60x20:22 37x10:11 3x2r0:22", false, false)]
    [InlineData("Agreement@1 Opinion@2", "60x20:22 27x10:11 10x11:11 3x2r0:22", false, false)]
    [InlineData("Agreement@1 Progress@1.5 Opinion@2", "97x20:222 3x2r0:222", false, false)]
    [InlineData("Agreement@1 Opinion@2", "60x20:22 20x2d0:33 17x10:11 3x2r0:22", false, false)]
    [InlineData("Agreement@1 Opinion@2", "87x20:22 10x2u1:22 3x2r0:22", false, false)]
    [InlineData("Agreement@1 Opinion@2", "97x20:22 3x2u1:22", true, false)]
    [InlineData("Progress@0.9 Agreement@1 Opinion@2", "97x20:222 3x2r0:222", true, true)]
    public void OpinionHidesTheResolvedAndTheSetOnlyWhereTheyGiveTheFewBack(string screens, string items, bool resolved, bool set)
    {
        const double Closed = 0.8;
        var campaign = WrittenCampaign.Read(Closed, screens, items);
        var told = new WatchedCampaign(campaign, limit: 5).Visits().Last();

        Assert.Equal((resolved, set), (told.Any(number => number.Name == "opinion resolved"), told.Any(number => number.Name == "opinion items")));
        Assert.Empty(KindsOf(campaign, limit: 5));
    }

    // Of five, two read by two when the progress told, and three measured after it: the difference is one item read since, or two and one of the first undecided, and the screens tell the same of both.
    [Fact]
    [Trait("Kind", "Property")]
    public void ThreeMeasuredAfterTwoToldDoNotSayHowManyWereReadSince()
    {
        var alike = new Standing(OfTwo: true, Stage: 0, Undecided: false, Diverged: false, Repeated: false);
        DrawnItem first = new(alike, Start, Start, After), since = new(alike, Moment, Moment, After), unread = new(alike, After, After, After);
        DrawnItem undecided = first with { Kind = alike with { Undecided = true, Reason = 1 } };
        (double, Visited)[] visits = [(Before, Visited.Progress), (Moment, Visited.Agreement)];
        DrawnCampaign[] campaigns = [new([first, first, since, unread, unread], EveryoneTwice: true, visits), new([first, undecided, since, since, unread], EveryoneTwice: true, visits)];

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

    // Of 200 campaigns a round. Drawn 22,277 closed and 29,609 open, by a rule that hid no more than this one, what came the most, always with the limit 3: StillTheSameFew in 2 of
    // 5,097 closed, so three in a round come by chance less than once in 10,000 rounds, and two would come three times in 1,000. AlreadyByAYes in 1 of the same. MomentsMixed came once, in 1,446 with
    // the limit 2, and never with the limits of these tests. SameByALongerSum came in none of 180,000.
    // EmptiedUnseen is the only other that may come twice (decision 0118): the count starts again at each limit, and a run of the test, which takes the three, has three of one limit by chance about twice
    // in 100,000, and 33 at most (95%).
    private static int MostPassedOver(PassedOver kind) => kind is PassedOver.StillTheSameFew or PassedOver.EmptiedUnseen ? 2 : 1;

    [Theory]
    [Trait("Kind", "Property")]
    [InlineData(nameof(PassedOver.StillTheSameFew), 2)]
    [InlineData(nameof(PassedOver.EmptiedUnseen), 2)]
    [InlineData(nameof(PassedOver.MomentsMixed), 1)]
    [InlineData(nameof(PassedOver.AlreadyByAYes), 1)]
    [InlineData(nameof(PassedOver.SameByALongerSum), 1)]
    public void KindThatComesMoreOftenThanItWasMeasuredToFails(string kind, int most)
    {
        (PassedOver, string)[] Of(int count) => [.. Enumerable.Range(0, count).Select(one => (Enum.Parse<PassedOver>(kind), $"zqx-{one}"))];

        PassesNoMoreThanMeasured(Of(most), limit: 3);

        Assert.Throws<Xunit.Sdk.TrueException>(() => PassesNoMoreThanMeasured(Of(most + 1), limit: 3));
    }

    private static void PassesNoMoreThanMeasured(IEnumerable<(PassedOver Kind, string Campaign)> passed, int limit)
    {
        foreach (var alike in passed.Distinct().GroupBy(one => one.Kind, one => one.Campaign))
        {
            var said = $"{alike.Key} passed over with the limit {limit}, {alike.Count()} of at most {MostPassedOver(alike.Key)}:\n{string.Join('\n', alike)}";
            TestContext.Current.SendDiagnosticMessage(said);
            Assert.True(alike.Count() <= MostPassedOver(alike.Key), said);
        }
    }

    /// <summary>Fails when the screens of a drawn campaign give a small group back, save the kinds the rule is known not to hide, and when one of them comes more often than it was measured to.</summary>
    private static void Weighs(Gen<DrawnCampaign> drawn, int limit, int terms, Action<DrawnCampaign>? also = null)
    {
        // How much may pass is of all the cases, whatever part drew it.
        ConcurrentBag<(PassedOver Kind, string Campaign)> passed = [];
        var budget = PropertyBudget.Declared with { Cases = PropertyBudget.Declared.Cases / Parts };
        foreach (var part in Enumerable.Range(1, Parts))
        {
            new PropertyRunner(Environment.GetEnvironmentVariable, budget, said => TestContext.Current.SendDiagnosticMessage($"part {part} of {Parts}: {said}")).Check(
                drawn,
                campaign =>
                {
                    _ = GivenBackByAnswers(campaign, limit, terms, byAYes: false, (kind, said) =>
                    {
                        Assert.True(kind is not PassedOver.None, said);
                        passed.Add((kind, $"{limit}, {WrittenCampaign.Of(campaign)}"));
                    });
                    also?.Invoke(campaign);
                },
                WrittenCampaign.Of);
        }

        PassesNoMoreThanMeasured(passed, limit);
    }

    // Of 101 items 60 were measured, with no total told; then 1 nobody had read was emptied, and 2 were read: the 62 decided of 100 less the 60 are the 2.
    [Fact]
    public void FewReadWhileTheTotalFellUntoldAreFoundAndNotTold()
    {
        var campaign = WrittenCampaign.Read(double.PositiveInfinity, "Agreement@1 Progress@3", "60x20:22 2x20:02 38x20:00 1x20:0a");

        Assert.Equal([PassedOver.None], KindsOf(campaign, limit: 5, hiding: false));
        Assert.Empty(KindsOf(campaign, limit: 5));
    }

    // Drawn once: weighed only by the totals told, the numbers did not add up, and the few they gave were left told; weighed with the real fall too, they are hidden.
    [Fact]
    public void FewGivenBackByNumbersThatOnlyAddUpWithTheRealFallAreNotTold()
    {
        var campaign = WrittenCampaign.Read(
            double.PositiveInfinity,
            "Agreement@0.24394681910049226 Agreement@0.4358754832689973 Progress@0.5213271881471085 Progress@0.689950885955582 Progress@0.8269650799617179",
            "3x20:00002 1x2u1:00aaa 1x20:02222 4x20:12ccc 6x20:00aaa 1x2d0:00123 4x2d0:00aaa 1x20:00012 4x20:22ccc 2x20:00022 1x2d0:23ddd 3x20:00000 1x20:22222 2x2d0:12ccc 1x2d0:02222 2x2d1:00aaa 1x2u1:22222 1x2d0:00002 1x2d1:00012 1x2d0:02333 1x2d0:00133 1x20:02ccc 1x2ud2:02222");

        Assert.Empty(KindsOf(campaign, limit: 3));
    }

    // Of 101 items 98 were measured, with no total told; then 5 were emptied: 96 with their text and the 5, if the opinion told them, less the 98 are 3 out of the measurement. In the second, 101 items were 99
    // when the progress first told, and then 94: of the 7 emptied, 2 were before that.
    [Theory]
    [InlineData("Agreement@1 Progress@2 Opinion@2", "93x20:22 5x20:2c 3x20:00", 96)]
    [InlineData("Progress@1 Progress@2 Opinion@2", "60x20:22 34x20:00 2x20:aa 5x20:0a", 94)]
    public void ItemsEmptiedAreNotToldByTheOpinionNorGiveASmallGroupBack(string screens, string items, int total)
    {
        var campaign = WrittenCampaign.Read(double.PositiveInfinity, screens, items);
        var told = new WatchedCampaign(campaign, limit: 5).Visits().Last();

        Assert.Equal(total, told.Last(number => number.IsTotal).Told);
        Assert.DoesNotContain(told, number => number.Name is ToldNumber.Emptied);
        Assert.Empty(KindsOf(campaign, limit: 5));
    }

    // Decision 0106. Of 101 items 98 were measured and then 5 emptied: 96 with their text and 5 without it, less the 98, are the 3 out of the measurement.
    [Fact]
    public void WhoReadsTheItemsByConditionFindsASmallGroupThatTheProgressDoesNotTell()
    {
        const int Few = 3;
        var campaign = WrittenCampaign.Read(double.PositiveInfinity, "Agreement@1 Progress@2", "93x20:22 5x20:2c 3x20:00");
        var gone = campaign.At(After).Count(item => item.Gone);
        ToldNumber[] conditions =
        [
            new("progress held", After, item => !item.Gone, campaign.Items.Count - gone, Weighed: false),
            new(ToldNumber.Emptied, After, item => item.Gone, gone, Weighed: false),
        ];
        var told = new WatchedCampaign(campaign, limit: 5).Visits().Last();

        Assert.True(
            ScreensAttack.Of([.. told, .. conditions], campaign.EveryoneTwice, 5, Terms).Any(one => one.Told == Few && one.IsTrueOf(campaign)),
            string.Join(", ", told.Select(number => $"{number.Told} {number.Name} at {number.Moment}")));
        Assert.DoesNotContain(told, number => conditions.Any(condition => condition.Name == number.Name));
        Assert.Empty(KindsOf(campaign, limit: 5));
    }

    /// <summary>The numbers the rule leaves told, with the limit 3, in the campaigns of the two tests that tell one more.</summary>
    private static bool LeftToldWithTheLimitThree(ToldNumber number) =>
        number.Name is not ("read twice" or "undecided" or "repeated" or "opinion missing" or "opinion reason 1" or "opinion reason 2");

    private static HashSet<PassedOver> KindsOf(DrawnCampaign campaign, int limit, Func<ToldNumber, bool>? heard = null, bool hiding = true, int terms = 4)
    {
        HashSet<PassedOver> kinds = [];
        _ = GivenBackByAnswers(campaign, limit, terms, byAYes: false, (kind, _) => kinds.Add(kind), heard, hiding);
        return kinds;
    }

    /// <summary>Fails when the screens give a small group back, save one that a yes of the opinion gives back with what was told before it: the opinion never hides an answer.</summary>
    /// <param name="byAYes">Whether to look also for what a yes gives back, which fails nothing by itself.</param>
    /// <param name="passes">Told of which kind each find is, and of its sums; without it, every find fails.</param>
    /// <param name="heard">Which of the numbers told are looked at; without it, all of them.</param>
    /// <param name="hiding">Whether the rule hides what it hides; when not, every number is told.</param>
    /// <returns>Whether a yes gave one back, when looked for.</returns>
    private static bool GivenBackByAnswers(DrawnCampaign campaign, int limit, int terms, bool byAYes = true, Action<PassedOver, string>? passes = null, Func<ToldNumber, bool>? heard = null, bool hiding = true)
    {
        HashSet<(string, double)> told = [];
        var byAnswers = false;
        double? firstTotal = null;
        foreach (var (visit, all) in new WatchedCampaign(campaign, hiding ? limit : 1).Visits().Index())
        {
            ToldNumber[] numbers = [.. all.Where(heard ?? (_ => true)).Select(number => number with { ToldBefore = told.Contains((number.Name, number.Moment)) })];

            // It may leave the screens, and is still the first.
            firstTotal ??= numbers.Where(number => number.IsTotal).Select(number => (double?)number.Moment).Min();

            // Told by fewer terms, a group the agreement gives back alone may look like another: what the shorter sums find is tried again with all of them.
            IReadOnlyList<GivenBack> Attack(IReadOnlyList<ToldNumber> given)
            {
                var found = ScreensAttack.Of(given, campaign.EveryoneTwice, limit, terms);
                return found is [] || terms == Terms ? found : ScreensAttack.Of(given, campaign.EveryoneTwice, limit, Terms);
            }

            ToldNumber[] Settling(bool withTheYes) => [.. numbers.Select(number => number with { Settled = number.ToldBefore || (withTheYes && number.IsYes) })];

            var settling = Settling(withTheYes: true);
            GivenBack[] found = [.. Attack(settling).Where(one => one.IsTrueOf(campaign))];
            var kind = passes is null || found is [] ? PassedOver.None : ScreensRead.KindOf(found, settling, campaign, firstTotal, Attack, Leaks);
            var said = string.Join('\n', found.Select(one => one.Said));

            // What nothing explains may be a group already given back that only a longer sum tells to be the same. It passes only when the longer sums find no group at all.
            if (passes is not null && found is not [] && kind is PassedOver.None && !ScreensAttack.Gives(settling, campaign, limit, TermsToConfirm))
            {
                kind = PassedOver.SameByALongerSum;
            }

            if (passes is null)
            {
                Assert.True(found is [], said);
            }
            else if (found is not [])
            {
                passes(kind, said);
            }

            byAnswers |= byAYes && numbers.Any(number => number.IsYes) && Attack(Settling(withTheYes: false)).Any(one => one.IsTrueOf(campaign));
            told.UnionWith(numbers.Select(number => (number.Name, number.Moment)));

            bool Leaks(DrawnCampaign other)
            {
                HashSet<PassedOver> kinds = [];
                _ = GivenBackByAnswers(other with { Visits = [.. campaign.Visits.Take(visit + 1)] }, limit, terms, byAYes: false, (kind, _) => kinds.Add(kind), heard, hiding);
                return kinds.Contains(PassedOver.None);
            }
        }

        return byAnswers;
    }
}
