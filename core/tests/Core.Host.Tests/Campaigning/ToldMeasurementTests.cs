using Core.Agreement;
using Core.Host.Campaigning;
using Core.Ingestion.Contracts.Measuring;
using Core.Persistence.Content.Measuring;
using static Core.Host.Tests.Campaigning.MeasurementCase;

namespace Core.Host.Tests.Campaigning;

/// <summary>What a measurement tells beside what the progress was telling when it was made, with the limit of five.</summary>
public sealed class ToldMeasurementTests
{
    private const CampaignNumbers Everything = CampaignNumbers.Decided | CampaignNumbers.Waiting | CampaignNumbers.Twice | CampaignNumbers.Items | CampaignNumbers.Rest;

    private static readonly ToldCampaign At = new(60, 38, 62, 202);

    /// <summary>Sixty-two items the two read, ten of them apart, and forty of one reading.</summary>
    private static Measurement Kept => View([.. Items(1, 52, A, A), .. Items(53, 10, A, B), .. Enumerable.Range(63, 40).Select(item => Read(item, "ZQX-222", A))]).Told[0].Kept;

    // 62 and 40 less 60 decided and 38 waiting are the 4 divergences still open.
    [Fact]
    public void WhatTheProgressToldHidesTheSingleReadingAndKeepsTheMeasured()
    {
        var kept = Kept with { ReadTwice = 62, Beside = new MeasurementSurroundings(10, At, [At with { Told = Everything }]) };

        var shown = Assert.IsType<ShownMeasurement>(Assert.Single(ToldMeasurement.Of([kept], Limit)).Shown);

        Assert.Equal((62, new ShownResult(null, null, Concealment.Together), 0), (shown.Total.Items, shown.SingleReading, shown.Undecided.Items));
    }

    [Fact]
    public void ProgressThatToldNothingHidesNothing()
    {
        var kept = Kept with { Beside = new MeasurementSurroundings(10, At, []) };

        var shown = Assert.IsType<ShownMeasurement>(Assert.Single(ToldMeasurement.Of([kept], Limit)).Shown);

        Assert.Equal((62, 40), (shown.Total.Items, shown.SingleReading.Items));
    }

    // Sixty-five read twice, told by the publication before the last, less the sixty-two measured: whatever else hides, the three left out come back.
    [Fact]
    public void NoOtherCountSparingItTheMeasurementHidesWhole()
    {
        var at = At with { Twice = 65 };
        var kept = Kept with { Beside = new MeasurementSurroundings(10, at, [at with { Told = CampaignNumbers.Decided }, at with { Told = CampaignNumbers.Twice }]) };

        var told = Assert.Single(ToldMeasurement.Of([kept], Limit));

        Assert.Equal((null, Concealment.Together), (told.Shown, told.Withheld));
    }

    // Nothing went on since the measurement before the opinion, which said nothing is left to read: so nobody waited then, and 72 less 55 and 11 are the 6 nobody had read at the first publication.
    [Fact]
    public void MeasurementAfterTheOpinionHidesWhatItAloneConfirms()
    {
        var at = new ToldCampaign(236, 0, 72, 238);
        ToldCampaign[] progress = [at with { Told = CampaignNumbers.Twice | CampaignNumbers.Items }, new(207, 11, 55, 238, Everything)];
        var opinion = at with { Told = CampaignNumbers.Missing, Open = 2 };
        var kept = View([.. Items(1, 68, A, A), .. Items(69, 4, A, B), .. Enumerable.Range(73, 166).Select(item => Read(item, "ZQX-222", A))]).Told[0].Kept;
        var before = kept with { Beside = new MeasurementSurroundings(4, at, progress) };
        var after = kept with { Beside = new MeasurementSurroundings(4, at, [.. progress, opinion]) };

        var told = ToldMeasurement.Of([after, before], limit: 10);

        Assert.Equal([(72, null, null), (72, 166, 0)], told.Select(one => (one.Shown?.Total.Items, one.Shown?.SingleReading.Items, one.Shown?.Undecided.Items)));
    }

    // Sixty read twice, told before the last ones were: of the sixty-two measured since, ten are new and eight of the sixty were left out undecided, so the two between count no item.
    [Fact]
    public void CountCloseByCoincidenceToTheMeasuredHidesNothing()
    {
        var at = new ToldCampaign(60, 38, 70, 202);
        var before = new ToldCampaign(50, 48, 60, 202, CampaignNumbers.Twice | CampaignNumbers.Items);
        var undecided = Items(103, 8, A, A).Select(reading => reading with { Categories = [], Principal = null });
        var measured = View([.. Items(1, 52, A, A), .. Items(53, 10, A, B), .. Enumerable.Range(63, 40).Select(item => Read(item, "ZQX-222", A)), .. undecided]).Told[0].Kept;

        var told = Assert.Single(ToldMeasurement.Of([measured with { ReadTwice = 60, Beside = new MeasurementSurroundings(10, at, [before]) }], Limit));

        Assert.Equal((62, 40, 8), (told.Shown?.Total.Items, told.Shown?.SingleReading.Items, told.Shown?.Undecided.Items));
    }

    // One of before the campaign was kept with it is taken as made now, and its divergences are the sets that differ.
    [Fact]
    public void ProgressIsToldEachMeasurementShownTheFirstMeasuredFirst()
    {
        var now = new ToldCampaign(90, 0, 80, 202);
        var few = View(Items(1, 3, A, A)).Told[0].Kept;
        var later = Kept with { Beside = new MeasurementSurroundings(11, At, []) };

        var told = ToldMeasurement.Telling([few, later, View([.. Items(1, 40, A, A), .. Items(41, 10, A, B)]).Told[0].Kept], [], now, Limit);

        Assert.Equal([(now, 50L, 10L), (At, 62L, 11L)], told.Select(one => (one.At, one.Measured!.Items, one.Measured.Diverged)));
    }
}
